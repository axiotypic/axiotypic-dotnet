// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.MachineLearning.Modeling;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Bayesian;

/// <summary>Explains fixed-effect regression predictions separately for each joint parameter draw.</summary>
/// <remarks>
/// Each subset takes its inputs from the query and the remaining inputs together from a reference row.
/// The fitted schema rebuilds interactions. The draw and the query's measurements stay fixed throughout.
/// Supply the entire fixed-effect predictor. The methods borrow frames, arrays and tensors for the duration
/// of the call. Keep them unchanged. The result owns its data and excludes future observation noise.
/// </remarks>
public static class PosteriorShap
{
    /// <summary>Explains one named coefficient block, preserving the source's draw order and normalized weights.</summary>
    /// <param name="spec">The fixed-effect regression specification used to declare the coefficients.</param>
    /// <param name="source">Joint parameter draws, possibly reweighted.</param>
    /// <param name="coefficients">Name of the block declared with the same design schema instance as the specification.</param>
    /// <param name="reference">Nonempty frame of equally weighted original reference rows.</param>
    /// <param name="rows">Nonempty frame of original rows to explain.</param>
    /// <param name="output">Scale on which predictions and contributions are averaged within each draw.</param>
    /// <param name="offsets">One fixed offset per query if the model used fixed offsets.</param>
    /// <param name="exposure">One positive exposure per query if the model used log exposure. Rates use unit exposure.</param>
    /// <param name="trials">One nonnegative trial count per query for expected successes only.</param>
    /// <param name="limits">Batch, evaluation and storage limits for the entire explanation.</param>
    /// <param name="cancellationToken">Checked between batches, draws and subsets.</param>
    /// <exception cref="KeyNotFoundException">The source lacks the named coefficient block.</exception>
    /// <exception cref="ArgumentException">The schema, rows, output, measurements or limits are invalid.</exception>
    /// <exception cref="NotSupportedException">Varying effects, unsupported input types, more than 30 inputs or a limit exceeded.</exception>
    /// <exception cref="OverflowException">A predictor, prediction or contribution exceeds the finite double range.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the calculation.</exception>
    public static PosteriorShapResult Exact(RegressionSpec spec, ParameterDraws source, string coefficients,
        IReadOnlyDataFrame reference, IReadOnlyDataFrame rows, FormulaShapOutput output, double[]? offsets = null,
        double[]? exposure = null, int[]? trials = null, ShapLimits? limits = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return Explain(spec, new CoefficientDraws(spec.Design.Schema, source, coefficients), reference, rows,
            output, offsets, exposure, trials, limits, cancellationToken);
    }

    /// <summary>Explains supplied joint coefficient draws in the column order of the regression design.</summary>
    /// <param name="spec">A fixed-effect specification that defines the column order, transformations and link.</param>
    /// <param name="coefficients">Joint draws by chain, draw and design column. Only zero-weight draws may contain nonfinite values.</param>
    /// <param name="reference">Nonempty frame of equally weighted original reference rows.</param>
    /// <param name="rows">Nonempty frame of original rows to explain.</param>
    /// <param name="output">Scale on which predictions and contributions are averaged within each draw.</param>
    /// <param name="weights">Finite nonnegative weights by chain and draw, with at least one positive entry.
    /// Weights are normalized across chains. Null gives equal weights.</param>
    /// <param name="offsets">One fixed offset per query if the model used fixed offsets.</param>
    /// <param name="exposure">One positive exposure per query if the model used log exposure. Rates use unit exposure.</param>
    /// <param name="trials">One nonnegative trial count per query for expected successes only.</param>
    /// <param name="limits">Batch, evaluation and storage limits for the entire explanation.</param>
    /// <param name="cancellationToken">Checked between batches, draws and subsets.</param>
    /// <exception cref="ArgumentException">A tensor, weight, input, output, measurement or limit is invalid.</exception>
    /// <exception cref="NotSupportedException">Varying effects, unsupported input types, more than 30 inputs or a limit exceeded.</exception>
    /// <exception cref="OverflowException">A predictor, prediction or contribution exceeds the finite double range.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the calculation.</exception>
    public static PosteriorShapResult ExactFromCoefficients(RegressionSpec spec, Tensor<double> coefficients,
        IReadOnlyDataFrame reference, IReadOnlyDataFrame rows, FormulaShapOutput output, Tensor<double>? weights = null,
        double[]? offsets = null, double[]? exposure = null, int[]? trials = null, ShapLimits? limits = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return Explain(spec, new CoefficientDraws(spec.Design.Schema, coefficients, weights), reference, rows,
            output, offsets, exposure, trials, limits, cancellationToken);
    }

    private static PosteriorShapResult Explain(RegressionSpec spec, CoefficientDraws draws,
        IReadOnlyDataFrame reference, IReadOnlyDataFrame rows, FormulaShapOutput output,
        double[]? offsets, double[]? exposure, int[]? trials, ShapLimits? limits, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(rows);
        token.ThrowIfCancellationRequested();
        if (spec.Varying.Count != 0)
        {
            throw new NotSupportedException("Only fixed-effect regressions are supported.");
        }

        var schema = spec.Design.Schema;
        var inputs = schema.Inputs.Count;
        if (inputs > 30)
        {
            throw new NotSupportedException("Exact enumeration supports at most 30 original inputs.");
        }

        var data = new FormulaRows(schema, reference, rows, token);
        var scale = new PredictionScale(spec.Response.Family, output, data.QueryCount, offsets, exposure, trials);
        if ((spec.Offset?.IsLogExposure == false) != (offsets is not null))
        {
            throw new ArgumentException("Supply one finite offset per query only for a fixed offset.", nameof(offsets));
        }

        if ((spec.Offset?.IsLogExposure == true) != (exposure is not null))
        {
            throw new ArgumentException("Supply one positive finite exposure per query only for log exposure.", nameof(exposure));
        }

        var batch = PosteriorBatch.Create(draws, data, scale, spec, limits ?? new ShapLimits());
        var weights = draws.Weights(token);
        var n = data.QueryCount;
        var bases = new double[n * weights.Length];
        var predictions = new double[bases.Length];
        var values = new double[bases.Length * inputs];
        var coefficients = new double[schema.ColumnCount];
        var vectors = new CoefficientVector?[batch.DrawCount];
        var effects = new ExactContributions(inputs);
        var first = 0;
        while (first < weights.Length)
        {
            var length = Math.Min(batch.DrawCount, weights.Length - first);
            for (var i = 0; i < length; i++)
            {
                token.ThrowIfCancellationRequested();
                vectors[i] = draws.Bind(schema, first + i, weights[first + i], coefficients);
            }

            for (var query = 0; query < n; query++)
            {
                batch.Calculate(query, vectors.AsSpan(0, length), token);
                for (var i = 0; i < length; i++)
                {
                    var row = (first + i) * n + query;
                    var contributions = values.AsSpan(row * inputs, inputs);
                    if (vectors[i] is null)
                    {
                        bases[row] = predictions[row] = double.NaN;
                        contributions.Fill(double.NaN);
                        continue;
                    }

                    var means = batch.Means(i);
                    bases[row] = means[0];
                    predictions[row] = means[^1];
                    effects.Calculate(means, contributions, query, token, batch.Remainders(i));
                }
            }

            first += length;
        }

        token.ThrowIfCancellationRequested();
        return new PosteriorShapResult(output, schema.Inputs.Select(input => input.Name).ToArray(),
            draws.Chains, draws.Draws, data.ReferenceCount, n, batch.Evaluations, weights, bases, predictions, values);
    }
}
