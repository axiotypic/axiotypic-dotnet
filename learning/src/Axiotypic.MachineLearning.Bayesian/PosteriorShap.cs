// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.MachineLearning.Modeling;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Bayesian;

/// <summary>Explains how much each input raises or lowers a regression prediction relative to a
/// reference group, using Shapley additive explanations (SHAP) for each coefficient draw.</summary>
/// <remarks>
/// <para>
/// A query is a row whose prediction you want to explain. A posterior draw is one set of plausible
/// coefficient values given the observations, the model and the prior (assumptions about the
/// coefficients before seeing the observations).
/// Use <see cref="Exact"/> with a named block of coefficients or <see cref="ExactFromCoefficients"/>
/// with an array of draws stored as a tensor. Both methods require fixed effects. Within a draw the
/// same coefficients apply to every row. Keeping them together preserves their dependence. For
/// example, a larger intercept might go with a smaller slope in the fitted model.
/// </para>
/// <para>
/// Start with the mean prediction for the reference rows. Replace inputs with the query values one at
/// a time and record how much the mean changes. An input's Shapley value is its average change over
/// all possible orders. For example, with age and group, measure the change due to age twice, once
/// when age enters first and once after group. Give these two changes equal weight. For three
/// inputs, each can enter first, second or last. Average the changes at each position, then give
/// the three positions equal weight.
/// See <see href="https://arxiv.org/abs/1705.07874">Lundberg and Lee on SHAP</see>.
/// </para>
/// <para>
/// Each comparison takes the remaining inputs together from one reference row. The formula rebuilds
/// centered columns, category indicators and interactions from the combined inputs. Each original
/// input gets one contribution. If all reference rows already match the query's group, replacing
/// group changes nothing. The comparison depends on the reference rows and cannot establish causation.
/// </para>
/// <para>
/// Choose the scale before averaging. For example, suppose two reference rows have predicted
/// probabilities of 0.5 and 0.9. Their mean is 0.7. The odds of success at probability p are
/// p / (1 − p), here 1 and 9. Averaging the natural logarithms of those odds gives ln(3).
/// Converting back to a probability gives 3 / (1 + 3) = 0.75.
/// The query's offset, exposure or trial count stays fixed throughout a comparison. Rates use unit exposure.
/// </para>
/// <para>
/// With p original inputs the method considers all 2^p subsets. The average over input orders is
/// exact up to rounding for each draw. The posterior estimates still have sampling error. They
/// describe uncertainty in the model output and exclude random variation in future observations.
/// Leave the frames, arrays and tensors unchanged until the call returns. The result owns its data.
/// </para>
/// <para>
/// To follow a long call, set <see cref="ShapLimits.Progress"/> and read the monitor from another thread.
/// One batch scores up to <see cref="ShapLimits.MaxBatchRows"/> rows with each draw in a group. A group has
/// at most that many draws, or fewer if the storage limit requires it.
/// </para>
/// <para>
/// The method first checks the row counts, column names and types, query measurements, limits and weights.
/// A call that fails here leaves the monitor unused, with null totals. Scoring then begins, and the method
/// checks the coefficients and the values in each row as it reaches them. A missing value, an unknown
/// category or an invalid coefficient can therefore stop a call after some batches. Use a fresh monitor for
/// the next call once the totals are set.
/// </para>
/// </remarks>
/// <example>
/// Suppose a panel needs one unit of paint per square meter on average. The model multiplies
/// width by height, so the contribution of each dimension depends on the other. Compare a panel
/// measuring 3 by 2 meters with a 1 by 1 meter panel. Changing width first adds 3 − 1 = 2 units
/// of paint. Changing width after height adds 6 − 2 = 4. Width gets their average, 3. Height gets
/// the average of 1 and 3, or 2. The starting value plus both changes gives 1 + 3 + 2 = 6.
/// This single draw illustrates the arithmetic without estimating uncertainty.
/// <code language="csharp">
/// using System.Numerics.Tensors;
/// using Axiotypic.DataFrames;
/// using Axiotypic.MachineLearning.Bayesian;
/// using Axiotypic.Statistics.Modeling;
///
/// ReadOnlyDataFrame panels =
/// [
///     ReadOnlySeries.Create([1d, 3, 1, 3], name: "width"),
///     ReadOnlySeries.Create([1d, 1, 2, 2], name: "height"),
///     ReadOnlySeries.Create([1d, 3, 2, 6], name: "paint"),
/// ];
/// var width = Formula.Continuous&lt;double&gt;("width");
/// var height = Formula.Continuous&lt;double&gt;("height");
/// var spec = Formula.Gaussian("paint").On(Formula.Intercept + width * height).Bind(panels);
///
/// // Coefficients for the intercept, width, height and their interaction.
/// var beta = Tensor.Create&lt;double&gt;([0, 0, 0, 1], [1, 1, 4]);
/// var result = PosteriorShap.ExactFromCoefficients(
///     spec, beta, panels.SliceRows(0, 1), panels.SliceRows(3, 1), PredictionScale.Mean);
/// for (var i = 0; i &lt; result.InputNames.Length; i++)
/// {
///     System.Console.WriteLine($"{result.InputNames[i]} adds {result.Values[0, 0, 0, i]}");
/// }
/// </code>
/// In F#, the tensor shape <c>[| 1n; 1n; 4n |]</c> describes one chain, one draw and four
/// coefficients. The suffix <c>n</c> makes each dimension a native integer. Although the model
/// has four coefficients, the output gives just two contributions, 3 for width and 2 for height.
/// <code language="fsharp">
/// open System
/// open System.Numerics.Tensors
/// open Axiotypic.DataFrames
/// open Axiotypic.MachineLearning.Bayesian
/// open Axiotypic.Statistics.Modeling
///
/// let panels =
///     ReadOnlyDataFrame.Create(
///         ReadOnlySeries.Create([| 1.; 3.; 1.; 3. |], name = "width"),
///         ReadOnlySeries.Create([| 1.; 1.; 2.; 2. |], name = "height"),
///         ReadOnlySeries.Create([| 1.; 3.; 2.; 6. |], name = "paint")
///     )
///
/// let width = Formula.Continuous&lt;float&gt;("width")
/// let height = Formula.Continuous&lt;float&gt;("height")
/// let spec = Formula.Gaussian("paint").On(Formula.Intercept + width * height).Bind(panels)
///
/// // Intercept, width, height, then width times height.
/// let beta = Tensor.Create([| 0.; 0.; 0.; 1. |], ReadOnlySpan [| 1n; 1n; 4n |])
/// let reference = panels.SliceRows(0, 1)
/// let query = panels.SliceRows(3, 1)
/// let result = PosteriorShap.ExactFromCoefficients(spec, beta, reference, query, PredictionScale.Mean)
///
/// for i in 0 .. result.InputNames.Length - 1 do
///     let change = result.SummarizeContribution(0, i)
///     printfn "%s adds %g" result.InputNames[i] change.Mean
/// </code>
/// </example>
public static class PosteriorShap
{
    /// <summary>Explains each draw of a named regression coefficient block from a Bayesian model.</summary>
    /// <param name="spec">The regression formula bound to the training data. It defines how to
    /// transform inputs into design columns and how to interpret the response.</param>
    /// <param name="source">Parameter draws, including any weights from reweighting. Each draw
    /// supplies all the coefficients for one explanation of every query.</param>
    /// <param name="coefficientBlockName">The name used to declare the entire coefficient block, including
    /// the intercept if present, with the same <c>spec.Design.Schema</c> instance. This is a
    /// name such as <c>"beta"</c> and never the coefficient values.</param>
    /// <param name="reference">One or more rows that define the starting prediction. They have equal
    /// weight within each draw and can differ from the training rows.</param>
    /// <param name="rows">One or more queries to explain. Both frames need each original input
    /// exactly once, with its training name and type and no missing values. Column order can differ.
    /// Neither frame needs the response.</param>
    /// <param name="scale">Use <see cref="PredictionScale.Mean"/> for Gaussian responses,
    /// <see cref="PredictionScale.Probability"/> or <see cref="PredictionScale.ExpectedSuccesses"/>
    /// for binomial responses, and <see cref="PredictionScale.ExpectedCount"/> or, with log exposure,
    /// <see cref="PredictionScale.Rate"/> for Poisson responses. All three families also support
    /// <see cref="PredictionScale.LinearPredictor"/>.</param>
    /// <param name="offsets">One finite number to add to the linear predictor per query, in every draw.
    /// Supply only for a model with a fixed offset, where it is required.</param>
    /// <param name="exposure">One finite, positive exposure per query, the same in every draw. Required
    /// only for a model with log exposure. <see cref="PredictionScale.Rate"/> still requires these values
    /// but uses one unit of exposure for every comparison.</param>
    /// <param name="trials">One nonnegative trial count per query, the same in every draw. Supply
    /// exactly when requesting <see cref="PredictionScale.ExpectedSuccesses"/>, even if training used a
    /// constant count.</param>
    /// <param name="limits">Positive bounds on work and array storage. The defaults allow up to 256
    /// rows and 256 draws per batch, ten million row predictions in total and 64 MiB of array data.
    /// Set <see cref="ShapLimits.Progress"/> to a fresh monitor to follow the prediction batches.</param>
    /// <param name="cancellationToken">Requests cancellation during input checks and between batches,
    /// draws and subsets.</param>
    /// <returns>Reference means, predictions and signed contributions in the original chain, draw
    /// and query order, with normalized draw weights.</returns>
    /// <remarks>
    /// Reuse the specification used to declare the block. Binding the same formula again creates
    /// a different schema. The method rebuilds the linear predictor from that block and the known
    /// offset. Any other terms you added separately to the model are missing from the explanation.
    /// To use draws from another source, see <see cref="ExactFromCoefficients"/>.
    /// </remarks>
    /// <example>
    /// Fit a binomial model to counts out of ten. For age 12, compare the expected number of successes
    /// in 20 trials with the average across the three training ages, also at 20 trials. In each draw,
    /// the age contribution is the difference between these two expectations. It can be fractional.
    /// The interval describes uncertainty in that difference. Check the sampling diagnostics before
    /// interpreting the estimates.
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.MachineLearning.Bayesian;
    /// using Axiotypic.Statistics;
    /// using Axiotypic.Statistics.Bayesian;
    /// using Axiotypic.Statistics.Modeling;
    ///
    /// ReadOnlyDataFrame training =
    /// [
    ///     ReadOnlySeries.Create([8d, 10, 12], name: "age"),
    ///     ReadOnlySeries.Create([3, 5, 7], name: "hits"),
    /// ];
    /// var age = Formula.Continuous&lt;double&gt;("age", Center.Mean);
    /// var spec = Formula.Binomial("hits", 10).On(Formula.Intercept + age).Bind(training);
    /// var model = new Model();
    /// var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 2));
    /// model.Observe("hits", spec, beta);
    /// var posterior = model.Sample(new NutsOptions(42) { Chains = 4, Warmup = 500, Draws = 1000 });
    /// System.Console.WriteLine(posterior.CheckSampling());
    ///
    /// ReadOnlyDataFrame query = [ReadOnlySeries.Create([12d], name: "age")];
    /// var result = PosteriorShap.Exact(spec, posterior, "beta", training, query,
    ///     PredictionScale.ExpectedSuccesses, trials: [20]);
    /// var baseline = result.SummarizeBaseValue(row: 0);
    /// var expected = result.SummarizePrediction(row: 0);
    /// var change = result.SummarizeContribution(row: 0, input: 0);
    /// System.Console.WriteLine($"Average over the three ages {baseline.Mean:F2} out of 20");
    /// System.Console.WriteLine($"Expected at age 12 {expected.Mean:F2} out of 20");
    /// System.Console.WriteLine($"Age contribution {change.Mean:F2} ({change.Lower:F2} to {change.Upper:F2})");
    /// </code>
    /// In F#, compare the same age at two trial counts. The named argument <c>trials</c> supplies
    /// one count per query. Doubling that count doubles the expected successes, the reference mean
    /// and the age contribution. The probability of success on one trial stays the same.
    /// <code language="fsharp">
    /// open Axiotypic.DataFrames
    /// open Axiotypic.MachineLearning.Bayesian
    /// open Axiotypic.Statistics
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let training =
    ///     ReadOnlyDataFrame.Create(
    ///         ReadOnlySeries.Create([| 8.; 10.; 12. |], name = "age"),
    ///         ReadOnlySeries.Create([| 3; 5; 7 |], name = "hits")
    ///     )
    ///
    /// let age = Formula.Continuous&lt;float&gt;("age", Center.Mean)
    /// let spec = Formula.Binomial("hits", 10).On(Formula.Intercept + age).Bind(training)
    /// let model = Model()
    /// let beta = model.Coefficients("beta", spec.Design.Schema, Normal(0., 2.))
    /// model.Observe("hits", spec, beta)
    /// let posterior = model.Sample(NutsOptions(42UL, Chains = 4, Warmup = 500, Draws = 1000))
    /// printfn "%O" (posterior.CheckSampling())
    ///
    /// let queries = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| 12.; 12. |], name = "age"))
    /// let trials = [| 10; 20 |]
    /// let result =
    ///     PosteriorShap.Exact(
    ///         spec, posterior, "beta", training, queries, PredictionScale.ExpectedSuccesses, trials = trials
    ///     )
    ///
    /// for row in 0 .. result.QueryCount - 1 do
    ///     let baseline = result.SummarizeBaseValue(row)
    ///     let expected = result.SummarizePrediction(row)
    ///     let change = result.SummarizeContribution(row, 0)
    ///     printfn "%d trials, reference %.2f, age 12 %.2f" trials[row] baseline.Mean expected.Mean
    ///     printfn "Age adds %.2f successes (95%% interval %.2f to %.2f)" change.Mean change.Lower change.Upper
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="KeyNotFoundException">The source has no variable with the given name.</exception>
    /// <exception cref="ArgumentException">The name is blank, the block uses a different schema,
    /// or the coefficients, frames, scale or query measurements are invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A batch, score or storage limit is not positive.</exception>
    /// <exception cref="NotSupportedException">The model has varying effects, an input type is unsupported,
    /// there are more than 30 original inputs, or the work exceeds a score, storage or array limit.</exception>
    /// <exception cref="OverflowException">Encoding an input or interaction, evaluating a prediction
    /// or calculating a contribution exceeds the finite range of a <see cref="double"/>.</exception>
    /// <exception cref="InvalidOperationException">The progress monitor already belongs to an explanation.</exception>
    /// <exception cref="OperationCanceledException">The call detected a cancellation request.</exception>
    public static PosteriorShapResult Exact(RegressionSpec spec, ParameterDraws source,
        string coefficientBlockName, IReadOnlyDataFrame reference, IReadOnlyDataFrame rows, PredictionScale scale,
        double[]? offsets = null, double[]? exposure = null, int[]? trials = null, ShapLimits? limits = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return Explain(spec, new CoefficientDraws(spec.Design.Schema, source, coefficientBlockName), reference, rows,
            scale, offsets, exposure, trials, limits, cancellationToken);
    }

    /// <summary>Explains predictions from supplied coefficient draws, optionally giving some draws
    /// more weight than others.</summary>
    /// <param name="spec">The regression formula bound to the training data. It defines how to
    /// transform inputs into design columns and how to interpret the response.</param>
    /// <param name="coefficients">A tensor indexed by [chain, draw, design column]. Supply at least
    /// one chain and one draw per chain. Keep coefficients from the same draw together, in the
    /// bound formula's column order, including any intercept, indicators and interactions. The method
    /// checks the number of columns but cannot detect coefficients in the wrong order.</param>
    /// <param name="reference">One or more rows that define the starting prediction. They have equal
    /// weight within each draw and can differ from the training rows.</param>
    /// <param name="rows">One or more queries to explain. Both frames need each original input
    /// exactly once, with its training name and type and no missing values. Column order can differ.
    /// Neither frame needs the response.</param>
    /// <param name="scale">Use <see cref="PredictionScale.Mean"/> for Gaussian responses,
    /// <see cref="PredictionScale.Probability"/> or <see cref="PredictionScale.ExpectedSuccesses"/>
    /// for binomial responses, and <see cref="PredictionScale.ExpectedCount"/> or, with log exposure,
    /// <see cref="PredictionScale.Rate"/> for Poisson responses. All three families also support
    /// <see cref="PredictionScale.LinearPredictor"/>.</param>
    /// <param name="weights">A [chain, draw] tensor of finite, nonnegative weights with at least one
    /// positive entry. Each weight belongs to a draw and applies to every query. Weights are normalized
    /// across all chains together. Null gives equal weights.</param>
    /// <param name="offsets">One finite number to add to the linear predictor per query, in every draw.
    /// Supply only for a model with a fixed offset, where it is required.</param>
    /// <param name="exposure">One finite, positive exposure per query, the same in every draw. Required
    /// only for a model with log exposure. <see cref="PredictionScale.Rate"/> still requires these values
    /// but uses one unit of exposure for every comparison.</param>
    /// <param name="trials">One nonnegative trial count per query, the same in every draw. Supply
    /// exactly when requesting <see cref="PredictionScale.ExpectedSuccesses"/>, even if training used a
    /// constant count.</param>
    /// <param name="limits">Positive bounds on work and array storage. The defaults allow up to 256
    /// rows and 256 draws per batch, ten million row predictions in total and 64 MiB of array data.
    /// Set <see cref="ShapLimits.Progress"/> to a fresh monitor to follow the prediction batches.</param>
    /// <param name="cancellationToken">Requests cancellation during input checks and between batches,
    /// draws and subsets.</param>
    /// <returns>Reference means, predictions and signed contributions in the original chain, draw
    /// and query order, with normalized draw weights.</returns>
    /// <remarks>
    /// <para>
    /// Read <c>spec.Design.Schema.Columns</c> in order to match coefficients to the design. The
    /// last dimension can be larger than the number of inputs. For example, a three-level group
    /// with treatment coding and an intercept uses two indicator coefficients but has one contribution.
    /// The method uses your coefficients directly. It never fits them to the response values.
    /// </para>
    /// <para>
    /// Only a draw supplied with weight zero may contain a nonfinite coefficient. Such a draw keeps
    /// its position with <see cref="double.NaN"/> results. A draw with finite coefficients is scored
    /// even if its weight is zero. The resource checks include every draw. Summaries skip draws with
    /// zero normalized weight, including tiny positive weights that round to zero during normalization.
    /// </para>
    /// <para>
    /// The method normalizes every set of weights, even one that already sums to one. Weights copied from a
    /// source can therefore change in the last digit. If a running total of the weights falls on the
    /// probability of an interval endpoint, that endpoint can differ by one draw from the one <see cref="Exact"/> gives.
    /// </para>
    /// </remarks>
    /// <example>
    /// For the two lines 4 − x and 1 + 2x, the average prediction at the reference inputs 0 and 2 is
    /// 3 for each line. At x = 3 they predict 1 and 7, so the contributions are −2 and 4. Giving the
    /// second draw three times the weight of the first gives a mean contribution of (−2 + 3 × 4) / 4 = 2.5.
    /// <code language="csharp">
    /// using System.Numerics.Tensors;
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.MachineLearning.Bayesian;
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
    ///     spec, beta, reference, query, PredictionScale.Mean, weights);
    /// // In the second draw the starting value plus the contribution gives 3 + 4 = 7.
    /// var prediction = result.BaseValues[0, 1, 0] + result.Values[0, 1, 0, 0];
    /// System.Console.WriteLine(prediction); // 7, the same as result.Predictions[0, 1, 0].
    /// var effect = result.SummarizeContribution(row: 0, input: 0, level: 0.5);
    /// // effect.Mean is 2.5 and effect.ProbabilityPositive is 0.75.
    /// // effect.Lower is -2 and effect.Upper is 4.
    /// </code>
    /// In F#, pass the tensor dimensions as a <c>ReadOnlySpan&lt;nativeint&gt;</c>. The suffix <c>n</c>
    /// makes <c>2n</c> a native integer. The first two dimensions of the coefficient tensor also
    /// give the shape of the weights. Only the second draw raises the prediction. Its raw weight
    /// of 3 becomes 3 / (1 + 3) = 0.75 after normalization.
    /// <code language="fsharp">
    /// open System
    /// open System.Numerics.Tensors
    /// open Axiotypic.DataFrames
    /// open Axiotypic.MachineLearning.Bayesian
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let reference =
    ///     ReadOnlyDataFrame.Create(
    ///         ReadOnlySeries.Create([| 0.; 2. |], name = "x"),
    ///         ReadOnlySeries.Create([| 1.; 5. |], name = "y")
    ///     )
    ///
    /// let x = Formula.Continuous&lt;float&gt;("x")
    /// let spec = Formula.Gaussian("y").On(Formula.Intercept + x).Bind(reference)
    /// let query = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| 3. |], name = "x"))
    ///
    /// // One chain, two draws, an intercept and a slope in each draw.
    /// let beta = Tensor.Create([| 4.; -1.; 1.; 2. |], ReadOnlySpan&lt;nativeint&gt;([| 1n; 2n; 2n |]))
    /// let weights = Tensor.Create([| 1.; 3. |], ReadOnlySpan&lt;nativeint&gt;([| 1n; 2n |]))
    /// let result =
    ///     PosteriorShap.ExactFromCoefficients(spec, beta, reference, query, PredictionScale.Mean, weights)
    ///
    /// // Select chain 0, draw 1. The same weight applies to every query in that draw.
    /// let second = result.Weights[ReadOnlySpan [| 0n; 1n |]]
    /// printfn "Second draw weight %g" second // 0.75
    /// let effect = result.SummarizeContribution(0, 0, level = 0.5)
    /// printfn "Mean %g, interval [%g, %g]" effect.Mean effect.Lower effect.Upper // 2.5, [-2, 4]
    /// printfn "Probability of a positive contribution: %.0f%%" (100. * effect.ProbabilityPositive) // 75%
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">A tensor has the wrong shape, a weight or coefficient is
    /// invalid, or the frames, scale or query measurements are invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A batch, score or storage limit is not positive.</exception>
    /// <exception cref="NotSupportedException">The model has varying effects, an input type is unsupported,
    /// there are more than 30 original inputs, or the work exceeds a score, storage or array limit.</exception>
    /// <exception cref="OverflowException">Encoding an input or interaction, evaluating a prediction
    /// or calculating a contribution exceeds the finite range of a <see cref="double"/>.</exception>
    /// <exception cref="InvalidOperationException">The progress monitor already belongs to an explanation.</exception>
    /// <exception cref="OperationCanceledException">The call detected a cancellation request.</exception>
    public static PosteriorShapResult ExactFromCoefficients(RegressionSpec spec, Tensor<double> coefficients,
        IReadOnlyDataFrame reference, IReadOnlyDataFrame rows, PredictionScale scale, Tensor<double>? weights = null,
        double[]? offsets = null, double[]? exposure = null, int[]? trials = null, ShapLimits? limits = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return Explain(spec, new CoefficientDraws(spec.Design.Schema, coefficients, weights), reference, rows,
            scale, offsets, exposure, trials, limits, cancellationToken);
    }

    private static PosteriorShapResult Explain(RegressionSpec spec, CoefficientDraws draws,
        IReadOnlyDataFrame reference, IReadOnlyDataFrame rows, PredictionScale scale,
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
        if ((spec.Offset?.IsLogExposure == false) != (offsets is not null))
        {
            throw new ArgumentException("Supply one finite offset per query only for a fixed offset.", nameof(offsets));
        }

        if ((spec.Offset?.IsLogExposure == true) != (exposure is not null))
        {
            throw new ArgumentException("Supply one positive finite exposure per query only for log exposure.", nameof(exposure));
        }

        // A rate needs exposure. Check the model's own requirement first, so that a caller who leaves
        // the exposure out hears about that argument and not about the scale.
        var queryScale = new QueryScale(spec.Response.Family, scale, data.QueryCount, offsets, exposure, trials);

        limits ??= new ShapLimits();
        var batch = PosteriorBatch.Create(draws, data, queryScale, spec, limits);
        var weights = draws.Weights(token);
        token.ThrowIfCancellationRequested();
        limits.Progress?.Begin(batch.BatchCount, 0);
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
        return new PosteriorShapResult(scale, schema.Inputs.Select(input => input.Name).ToArray(),
            draws.Chains, draws.Draws, data.ReferenceCount, n, batch.Evaluations, weights, bases, predictions, values);
    }
}
