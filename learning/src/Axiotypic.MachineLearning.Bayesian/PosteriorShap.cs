// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.MachineLearning.Modeling;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Bayesian;

/// <summary>Explains how much each input contributes to a regression prediction and how uncertain
/// that contribution is under the fitted model.</summary>
/// <remarks>
/// <para>
/// A posterior draw is one set of plausible coefficient values given the data, model and prior.
/// The same input can give different predictions across draws. These methods explain each draw
/// separately, keeping its coefficients together. They require a fixed-effect model, with one set
/// of coefficients shared by all rows within a draw.
/// </para>
/// <para>
/// Start at the mean prediction for the reference rows. Replace inputs with the query values one at
/// a time and record how much the mean changes. The contribution of an input is its average change
/// over all possible orders. This is its Shapley value. For example, with age and group, measure
/// the change due to age twice, once when age enters first and once when it enters after group.
/// The average of these two changes is the contribution of age.
/// See <see href="https://arxiv.org/abs/1705.07874">Lundberg and Lee on SHAP</see>.
/// </para>
/// <para>
/// The calculation visits every subset of original inputs. Within each comparison the remaining
/// inputs come together from one reference row. The bound formula rebuilds centered columns, group
/// indicators and interactions, keeping the query's offset, exposure or trial count fixed as applicable.
/// Changing the reference group can change a contribution. It describes a model comparison and does
/// not establish a causal effect.
/// </para>
/// <para>
/// Exact enumeration removes the need to sample input orders. The posterior summaries still depend
/// on the draws supplied and exclude random variation in a future observation. Leave the frames,
/// arrays and tensors unchanged until the call returns. The result owns its data.
/// </para>
/// </remarks>
public static class PosteriorShap
{
    /// <summary>Explains each draw of a named regression coefficient block from a Bayesian model.</summary>
    /// <param name="spec">The regression formula bound to the training data. It defines how to
    /// transform inputs into design columns and how to interpret the response.</param>
    /// <param name="source">Joint parameter draws. The calculation retains any reweighting.</param>
    /// <param name="coefficients">The name used to declare the entire coefficient block, including
    /// the intercept if present, with the same <c>spec.Design.Schema</c> instance.</param>
    /// <param name="reference">Nonempty comparison group. Each row has equal weight.</param>
    /// <param name="rows">Nonempty set of queries to explain. Both frames must contain the original
    /// inputs with the names and types used by the formula. Column order can differ.</param>
    /// <param name="output">The scale on which to average predictions and measure changes, for example
    /// <see cref="FormulaShapOutput.Probability"/> for the probability of one success in one trial.</param>
    /// <param name="offsets">One finite number to add to the linear predictor per query.
    /// Supply only for a model with a fixed offset, where it is required.</param>
    /// <param name="exposure">One finite, positive exposure per query. Required only for a model with
    /// log exposure. <see cref="FormulaShapOutput.Rate"/> still requires these values but uses one unit
    /// of exposure for every comparison.</param>
    /// <param name="trials">One nonnegative trial count per query. Supply exactly when requesting
    /// <see cref="FormulaShapOutput.ExpectedSuccesses"/>, even if training used a constant count.</param>
    /// <param name="limits">Positive bounds on batch size, scores and array storage. Null uses the
    /// defaults in <see cref="ShapLimits"/>. This method ignores <see cref="ShapLimits.Progress"/>.</param>
    /// <param name="cancellationToken">Requests cancellation during input checks and between batches,
    /// draws and subsets.</param>
    /// <returns>Reference means, predictions and signed contributions in the original chain, draw
    /// and query order, with normalized draw weights.</returns>
    /// <remarks>
    /// Reuse the specification used to declare the block. Binding the same formula again creates
    /// a different schema. The block must account for the full linear predictor apart from any known
    /// offset. To use draws from another source, see <see cref="ExactFromCoefficients"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="KeyNotFoundException">The source has no variable with the given name.</exception>
    /// <exception cref="ArgumentException">The name is blank, the block uses a different schema,
    /// or the coefficients, frames, output scale or query measurements are invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A batch, score or storage limit is not positive.</exception>
    /// <exception cref="NotSupportedException">The model has varying effects, an input type is unsupported,
    /// there are more than 30 original inputs, or the work exceeds a score, storage or array limit.</exception>
    /// <exception cref="OverflowException">A linear predictor, prediction or contribution exceeds the
    /// finite range of a <see cref="double"/>.</exception>
    /// <exception cref="OperationCanceledException">The call detected a cancellation request.</exception>
    public static PosteriorShapResult Exact(RegressionSpec spec, ParameterDraws source, string coefficients,
        IReadOnlyDataFrame reference, IReadOnlyDataFrame rows, FormulaShapOutput output, double[]? offsets = null,
        double[]? exposure = null, int[]? trials = null, ShapLimits? limits = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return Explain(spec, new CoefficientDraws(spec.Design.Schema, source, coefficients), reference, rows,
            output, offsets, exposure, trials, limits, cancellationToken);
    }

    /// <summary>Explains predictions from supplied coefficient draws, optionally giving some draws
    /// more weight than others.</summary>
    /// <param name="spec">The regression formula bound to the training data. It defines how to
    /// transform inputs into design columns and how to interpret the response.</param>
    /// <param name="coefficients">A tensor indexed by [chain, draw, design column]. Supply at least
    /// one chain and one draw per chain. Each vector must follow the column order of the bound formula,
    /// including any intercept, indicators and interactions.</param>
    /// <param name="reference">Nonempty comparison group. Each row has equal weight.</param>
    /// <param name="rows">Nonempty set of queries to explain. Both frames must contain the original
    /// inputs with the names and types used by the formula. Column order can differ.</param>
    /// <param name="output">The scale on which to average predictions and measure changes, for example
    /// <see cref="FormulaShapOutput.Probability"/> for the probability of one success in one trial.</param>
    /// <param name="weights">A [chain, draw] tensor of finite, nonnegative weights with at least one
    /// positive entry. Weights are normalized across all chains together. Null gives equal weights.</param>
    /// <param name="offsets">One finite number to add to the linear predictor per query.
    /// Supply only for a model with a fixed offset, where it is required.</param>
    /// <param name="exposure">One finite, positive exposure per query. Required only for a model with
    /// log exposure. <see cref="FormulaShapOutput.Rate"/> still requires these values but uses one unit
    /// of exposure for every comparison.</param>
    /// <param name="trials">One nonnegative trial count per query. Supply exactly when requesting
    /// <see cref="FormulaShapOutput.ExpectedSuccesses"/>, even if training used a constant count.</param>
    /// <param name="limits">Positive bounds on batch size, scores and array storage. Null uses the
    /// defaults in <see cref="ShapLimits"/>. This method ignores <see cref="ShapLimits.Progress"/>.</param>
    /// <param name="cancellationToken">Requests cancellation during input checks and between batches,
    /// draws and subsets.</param>
    /// <returns>Reference means, predictions and signed contributions in the original chain, draw
    /// and query order, with normalized draw weights.</returns>
    /// <remarks>
    /// Only a draw supplied with weight zero may contain a nonfinite coefficient. Such a draw keeps
    /// its position with <see cref="double.NaN"/> results. A draw with finite coefficients is scored
    /// even if its weight is zero. Summaries ignore zero weights. The resource checks include every draw.
    /// </remarks>
    /// <example>
    /// For the two lines 4 − x and 1 + 2x, the average prediction at the reference inputs 0 and 2 is
    /// 3 for each line. At x = 3 they predict 1 and 7, so the contributions are −2 and 4. Giving the
    /// second draw three times the weight of the first gives a mean contribution of (−2 + 3 × 4) / 4.
    /// <code>
    /// using System.Numerics.Tensors;
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.MachineLearning.Bayesian;
    /// using Axiotypic.MachineLearning.Modeling;
    /// using Axiotypic.Statistics.Modeling;
    ///
    /// ReadOnlyDataFrame reference =
    /// [
    ///     ReadOnlySeries.Create([0d, 2], name: "x"),
    ///     ReadOnlySeries.Create([1d, 5], name: "y"),
    /// ];
    /// ReadOnlyDataFrame query = [ReadOnlySeries.Create([3d], name: "x")];
    /// var x = Formula.Continuous&lt;double&gt;("x");
    /// var spec = Formula.Gaussian("y").On(Formula.Intercept + x).Bind(reference);
    ///
    /// // One chain, two draws, two coefficients per draw (intercept, slope).
    /// var beta = Tensor.Create&lt;double&gt;([4, -1, 1, 2], [1, 2, 2]);
    /// var weights = Tensor.Create&lt;double&gt;([1, 3], [1, 2]);
    /// var result = PosteriorShap.ExactFromCoefficients(
    ///     spec, beta, reference, query, FormulaShapOutput.Mean, weights);
    /// var effect = result.SummarizeContribution(row: 0, input: 0, level: 0.5);
    /// // effect.Mean is 2.5 and effect.ProbabilityPositive is 0.75.
    /// // effect.Lower is -2 and effect.Upper is 4.
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">A tensor has the wrong shape, a weight or coefficient is
    /// invalid, or the frames, output scale or query measurements are invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A batch, score or storage limit is not positive.</exception>
    /// <exception cref="NotSupportedException">The model has varying effects, an input type is unsupported,
    /// there are more than 30 original inputs, or the work exceeds a score, storage or array limit.</exception>
    /// <exception cref="OverflowException">A linear predictor, prediction or contribution exceeds the
    /// finite range of a <see cref="double"/>.</exception>
    /// <exception cref="OperationCanceledException">The call detected a cancellation request.</exception>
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
        // Each weight index identifies one (chain, draw) pair. Store all queries for that pair
        // together so summaries can use the same weight for every prediction and contribution.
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
