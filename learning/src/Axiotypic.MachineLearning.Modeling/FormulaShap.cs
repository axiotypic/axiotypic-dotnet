// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Explains how the original inputs of a fitted regression formula contribute to a prediction.</summary>
public static class FormulaShap
{
    /// <summary>Computes exact Shapley values by comparing the query with equally weighted reference rows.</summary>
    /// <param name="fit">A fitted Gaussian, binomial or Poisson regression.</param>
    /// <param name="reference">A nonempty frame of observations that define the starting point for comparison.</param>
    /// <param name="rows">A nonempty frame of queries to explain. Both frames need complete values for the
    /// original predictor names and types. Column order can differ. Extra columns such as the response are ignored.</param>
    /// <param name="scale">Use Mean for Gaussian, Probability or ExpectedSuccesses for binomial, and ExpectedCount
    /// or, with log exposure, Rate for Poisson. LinearPredictor gives the Gaussian mean, log odds or log expected count.</param>
    /// <param name="offsets">One finite fixed offset per query if the fit used fixed offsets. Otherwise leave null.</param>
    /// <param name="exposure">One positive finite exposure in original units per query if the fit used log exposure,
    /// including for rates. Otherwise leave null.</param>
    /// <param name="trials">One nonnegative trial count per query for ExpectedSuccesses only.</param>
    /// <param name="limits">Positive limits on batch rows, total rows scored and storage, or null for the defaults.
    /// This method does not report progress.</param>
    /// <param name="cancellationToken">A token checked between prediction batches and during enumeration.</param>
    /// <returns>For each query, a base value, a prediction and one signed contribution per original input,
    /// all on the chosen scale.</returns>
    /// <remarks>
    /// Start with the mean prediction over the reference rows. Replace one input at a time with its query
    /// value, keeping the other reference inputs together in each row. The change in the mean when an input
    /// enters, averaged over all possible orders, is its Shapley value. The fitted schema rebuilds indicators
    /// and interactions after each change. The comparisons can combine values rarely seen together and do
    /// not establish cause and effect.
    /// <para>Each comparison uses the query's offset, exposure or trial count, including for the base value.
    /// Rates use one unit of exposure. Predictions are converted to the requested scale before averaging.
    /// For example, a contribution of 0.05 on the probability scale adds five percentage points.</para>
    /// <para>The calculation visits all <c>2^p</c> subsets of the <c>p</c> original inputs. Keep the frames and
    /// arrays unchanged until it finishes.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">The fit or either frame is null.</exception>
    /// <exception cref="ArgumentException">An input, level, scale, offset, exposure, trial count or limit is invalid.</exception>
    /// <exception cref="InvalidOperationException">LinearPredictor was requested for a binomial or Poisson fit
    /// loaded without its training specification.</exception>
    /// <exception cref="NotSupportedException">There are more than 30 original inputs, an input type is unsupported
    /// or the request exceeds a work or storage limit.</exception>
    /// <exception cref="ArithmeticException">A prediction or contribution is outside the finite double range.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the calculation.</exception>
    public static FormulaShapResult Exact(RegressionFit fit, IReadOnlyDataFrame reference, IReadOnlyDataFrame rows,
        PredictionScale scale, double[]? offsets = null, double[]? exposure = null, int[]? trials = null,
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
        var queryScale = new QueryScale(family, scale, n, offsets, exposure, trials);
        var fullMask = (1 << inputs) - 1;
        var batch = CheckSize(data, fit.Schema, queryScale.SharedBase, limits ?? new ShapLimits());
        var values = new double[n * inputs];
        var baseValues = new double[n];
        var predictions = new double[n];
        (double Center, double Remainder) baseline = default;
        var effects = new ExactContributions(inputs);
        long evaluations = 0;
        long batches = 0;

        var context = new Query(fit, queryScale);
        for (var query = 0; query < n; query++)
        {
            if (inputs > 0 && (query == 0 || !queryScale.SharedBase))
            {
                baseline = Mean(0);
            }

            // Accumulate each mean with its rounding remainder before moving on to the next subset.
            for (var mask = 1; mask < fullMask; mask++)
            {
                effects.Add(mask, Mean(mask));
            }

            // When the formula has no inputs, the query is also the empty subset.
            var prediction = Mean(fullMask).Center;
            baseValues[query] = inputs == 0 ? prediction : baseline.Center;
            predictions[query] = prediction;
            effects.Finish(baseline, prediction, values.AsSpan(query * inputs, inputs), query);

            (double Center, double Remainder) Mean(int mask)
            {
                var count = mask == fullMask ? 1 : data.ReferenceCount;
                evaluations += count;
                return context.Mean(data, query, mask, count, batch, ref batches, cancellationToken);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new FormulaShapResult(scale, fit.Schema.Inputs.Select(input => input.Name).ToArray(),
            baseValues, predictions, values, data.ReferenceCount, evaluations, batches);
    }

    private static int CheckSize(FormulaRows data, DesignSchema schema, bool sharedBase, ShapLimits limits)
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
        var bytes = sizeof(double) * (cells + 2L * n) + ExactContributions.Bytes(inputs) +
            3L * IntPtr.Size * inputs + (Int128)batch * rowBytes;
        if (bytes > limits.MaxBytes)
        {
            throw new NotSupportedException($"Need {bytes} bytes of array data. The limit is {limits.MaxBytes}.");
        }

        return batch;
    }

    private readonly record struct Query(RegressionFit Fit, QueryScale Scale)
    {
        internal (double Center, double Remainder) Mean(FormulaRows data, int query, int mask, int count,
            int batch, ref long batches, CancellationToken token)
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

            return total.Mean(count);
        }

        private double[] Predict(DesignMatrix design, int query)
        {
            var offset = Scale.BatchOffset(query, design.RowCount);
            if (Scale.Name == PredictionScale.LinearPredictor && Fit is CountFit)
            {
                return Fit.Specification.LinearPredictor(design, Fit.Coefficients, offset);
            }

            return Scale.ApplyTrials(Fit.PredictMean(design, offset), query, design, Fit.Coefficients, offset);
        }
    }
}
