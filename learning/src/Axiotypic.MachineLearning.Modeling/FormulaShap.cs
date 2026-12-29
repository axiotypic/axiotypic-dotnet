// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Explains fixed-effect regression predictions by original formula input.</summary>
public static class FormulaShap
{
    /// <summary>Calculates exact Shapley values relative to equally weighted reference rows.</summary>
    /// <param name="fit">A fitted Gaussian, binomial or Poisson model.</param>
    /// <param name="reference">Nonempty reference frame with the original named predictors.</param>
    /// <param name="rows">Nonempty query frame with the same predictor names and types. Column order can differ.</param>
    /// <param name="output">The scale on which predictions are averaged and contributions add up.</param>
    /// <param name="offsets">One fresh fixed offset per query if the fit used fixed offsets.</param>
    /// <param name="exposure">One positive exposure per query if the fit used log exposure. Supply unlogged values.</param>
    /// <param name="trials">One nonnegative trial count per query for expected successes only.</param>
    /// <param name="limits">Bounds on batch rows, total predictions and storage, or null for the defaults.</param>
    /// <param name="cancellationToken">Checked between prediction batches and during enumeration.</param>
    /// <remarks>
    /// Each subset takes the included inputs from the query and the rest together from each reference row.
    /// The fitted schema rebuilds all encoded columns and interactions. The query's offset, exposure and trial
    /// count apply to every comparison, including its base value. Rates use one unit of exposure.
    /// The call borrows both frames and all arrays. Unused columns, including the response, are ignored.
    /// </remarks>
    /// <exception cref="ArgumentException">An input, level, output scale, offset, exposure, trial count or limit is invalid.</exception>
    /// <exception cref="InvalidOperationException">The linear predictor of a count fit requires its training specification.</exception>
    /// <exception cref="NotSupportedException">More than 30 original inputs, or the request exceeds a work or storage limit.</exception>
    /// <exception cref="ArithmeticException">A prediction or contribution is outside the finite double range.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the calculation.</exception>
    public static FormulaShapResult Exact(RegressionFit fit, IReadOnlyDataFrame reference, IReadOnlyDataFrame rows,
        FormulaShapOutput output, double[]? offsets = null, double[]? exposure = null, int[]? trials = null,
        ShapLimits? limits = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fit);
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(rows);
        cancellationToken.ThrowIfCancellationRequested();
        var inputs = fit.Schema.Inputs.Count;
        if (inputs > 30)
        {
            throw new NotSupportedException("Exact enumeration supports at most 30 original inputs.");
        }

        var data = new FormulaRows(fit.Schema, reference, rows, cancellationToken);
        var n = data.QueryCount;
        var family = fit switch
        {
            GaussianFit => Family.Gaussian,
            BinomialFit => Family.Binomial,
            PoissonFit => Family.Poisson,
        };
        var scale = new PredictionScale(family, output, n, offsets, exposure, trials);
        var subsets = 1 << inputs;
        var batch = CheckSize(data, fit.Schema, subsets, scale.SharedBase, limits ?? new ShapLimits());
        var values = new double[n * inputs];
        var baseValues = new double[n];
        var predictions = new double[n];
        var means = new double[subsets];
        var effects = new ExactContributions(inputs);
        long evaluations = 0;
        long batches = 0;

        var context = new Query(fit, scale);
        for (var query = 0; query < n; query++)
        {
            // Only the empty subset can be shared. An intercept-only formula has just the complete query.
            var firstMask = scale.SharedBase && query > 0 && inputs > 0 ? 1 : 0;
            for (var mask = firstMask; mask < subsets; mask++)
            {
                var count = mask == subsets - 1 ? 1 : data.ReferenceCount;
                means[mask] = context.Mean(data, query, mask, count, batch, ref batches, cancellationToken);
                evaluations += count;
            }

            baseValues[query] = means[0];
            predictions[query] = means[^1];
            effects.Calculate(means, values.AsSpan(query * inputs, inputs), query, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new FormulaShapResult(output, fit.Schema.Inputs.Select(input => input.Name).ToArray(),
            baseValues, predictions, values, data.ReferenceCount, evaluations, batches);
    }

    private static int CheckSize(FormulaRows data, DesignSchema schema, int subsets, bool sharedBase, ShapLimits limits)
    {
        limits.CheckPositive(nameof(limits));

        var n = data.QueryCount;
        var b = data.ReferenceCount;
        var inputs = schema.Inputs.Count;
        var evaluations = data.Evaluations(sharedBase);
        if (evaluations > limits.MaxEvaluations)
        {
            throw new NotSupportedException($"Need {evaluations} scores. The limit is {limits.MaxEvaluations}.");
        }

        var batch = inputs == 0 ? 1 : Math.Min(b, limits.MaxBatchRows);
        var cells = (long)n * inputs;
        if (cells > Array.MaxLength || n > Array.MaxLength || (long)batch * schema.ColumnCount > Array.MaxLength)
        {
            throw new NotSupportedException("A prediction batch or result exceeds the maximum array length.");
        }

        // Include mixed inputs, the schema's numeric inputs and design, scores and two copies of any offset.
        var rowBytes = data.BytesPerRow + sizeof(double) * (inputs + (long)schema.ColumnCount + 3);
        var bytes = sizeof(double) * (cells + 2L * n + subsets) + ExactContributions.Bytes(inputs) +
            3L * IntPtr.Size * inputs + (Int128)batch * rowBytes;
        if (bytes > limits.MaxBytes)
        {
            throw new NotSupportedException($"Need {bytes} bytes of array data. The limit is {limits.MaxBytes}.");
        }

        return batch;
    }

    private readonly record struct Query(RegressionFit Fit, PredictionScale Scale)
    {
        internal double Mean(FormulaRows data, int query, int mask, int count, int batch, ref long batches,
            CancellationToken token)
        {
            var total = new CompensatedTotal();
            var first = 0;
            while (first < count)
            {
                token.ThrowIfCancellationRequested();
                var length = Math.Min(batch, count - first);
                var design = data.Transform(query, mask, first, length);
                var scores = Predict(design, query);
                for (var i = 0; i < length; i++)
                {
                    if (!double.IsFinite(scores[i]))
                    {
                        throw new OverflowException($"Nonfinite prediction for query {query}, subset {mask}, row {first + i}.");
                    }

                    total.Add(scores[i]);
                }

                batches++;
                first += length;
            }

            return total.DivideBy(count);
        }

        private double[] Predict(DesignMatrix design, int query)
        {
            var offset = Scale.BatchOffset(query, design.RowCount);
            if (Scale.Output == FormulaShapOutput.LinearPredictor && Fit is CountFit)
            {
                return Fit.Specification.LinearPredictor(design, Fit.Coefficients, offset);
            }

            return Scale.ApplyTrials(Fit.PredictMean(design, offset), query, design, Fit.Coefficients, offset);
        }
    }
}
