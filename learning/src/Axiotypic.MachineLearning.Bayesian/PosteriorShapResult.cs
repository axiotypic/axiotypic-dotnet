// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Content;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Bayesian;

/// <summary>Predictions and Shapley contributions for every query and coefficient draw.</summary>
/// <remarks>
/// <para>
/// A query is a row to explain. A draw contains a complete set of regression coefficients.
/// For one query and draw, start with <see cref="BaseValues"/> (the mean prediction for the reference
/// rows). Add the signed contributions in <see cref="Values"/> for that query and draw to recover
/// <see cref="Predictions"/> up to rounding. For example, starting at 0.50 and adding 0.12 for age
/// and −0.03 for group gives a predicted probability of 0.59.
/// </para>
/// <para>
/// This addition also works for weighted means across draws. Use <see cref="SummarizeBaseValue"/>
/// for the starting point and <see cref="SummarizeContribution"/> for the direction and size of each
/// change. Interval endpoints can come from different draws, so use <see cref="SummarizePrediction"/>
/// to find the prediction's interval. To rank inputs by magnitude, use <see cref="ToContent"/> or
/// <see cref="SummarizeMeanAbsoluteContribution"/>.
/// </para>
/// <para>
/// The result owns its arrays. All indices start at zero. The read-only views preserve the source's
/// chain and draw order, including draws with zero weight. If a zero-weight draw had a nonfinite
/// coefficient, its prediction, starting value and contributions are <see cref="double.NaN"/>.
/// All summaries ignore zero weights. When doing your own calculations, skip zero weights before
/// reading values. Multiplying a missing value by zero still gives <see cref="double.NaN"/>.
/// </para>
/// </remarks>
/// <example>
/// Compare a rate per hour with a count over several hours. Suppose one draw gives a rate of
/// 2^x events per hour. The reference rates at x = 0 and 1 average 1.5. At x = 2 the rate is 4,
/// so x adds 2.5 events per hour. For three hours the corresponding expected counts are 4.5 and
/// 12, a change of 7.5. The query exposure applies to the reference rows too.
/// <code language="csharp">
/// using System;
/// using System.Numerics.Tensors;
/// using Axiotypic.DataFrames;
/// using Axiotypic.MachineLearning.Bayesian;
/// using Axiotypic.Statistics.Modeling;
///
/// ReadOnlyDataFrame reference =
/// [
///     ReadOnlySeries.Create([0d, 1], name: "x"),
///     ReadOnlySeries.Create([1d, 1], name: "hours"),
///     ReadOnlySeries.Create([1, 2], name: "events"),
/// ];
/// var x = Formula.Continuous&lt;double&gt;("x");
/// var spec = Formula.Poisson("events")
///     .On(Formula.Intercept + x, offset: Formula.LogExposure("hours")).Bind(reference);
/// ReadOnlyDataFrame queries = [ReadOnlySeries.Create([2d, 2], name: "x")];
///
/// // A slope of ln(2) on the log scale doubles the rate for each unit increase in x.
/// var beta = Tensor.Create&lt;double&gt;([0, Math.Log(2)], [1, 1, 2]);
/// double[] hours = [1, 3];
/// var rates = PosteriorShap.ExactFromCoefficients(
///     spec, beta, reference, queries, PredictionScale.Rate, exposure: hours);
/// var counts = PosteriorShap.ExactFromCoefficients(
///     spec, beta, reference, queries, PredictionScale.ExpectedCount, exposure: hours);
///
/// for (var row = 0; row &lt; counts.QueryCount; row++)
/// {
///     Console.WriteLine($"Hours {hours[row]}, rate change {rates.Values[0, 0, row, 0]:F1}, " +
///         $"count change {counts.Values[0, 0, row, 0]:F1}");
/// }
/// </code>
/// In F#, <c>log 2.</c> is the natural logarithm of 2. The model predicts the log rate, so this
/// slope doubles the rate each time x increases by one. Pass the hours for each query as
/// <c>exposure</c> on both scales. The rate contribution stays at 2.5 per hour. The count
/// contribution increases from 2.5 to 7.5 when the observation period triples.
/// <code language="fsharp">
/// open System
/// open System.Numerics.Tensors
/// open Axiotypic.DataFrames
/// open Axiotypic.MachineLearning.Bayesian
/// open Axiotypic.Statistics.Modeling
///
/// let reference =
///     ReadOnlyDataFrame.Create(
///         ReadOnlySeries.Create([| 0.; 1. |], name = "x"),
///         ReadOnlySeries.Create([| 1.; 1. |], name = "hours"),
///         ReadOnlySeries.Create([| 1; 2 |], name = "events")
///     )
///
/// let x = Formula.Continuous&lt;float&gt;("x")
/// let formula = Formula.Poisson("events").On(Formula.Intercept + x, offset = Formula.LogExposure("hours"))
/// let spec = formula.Bind(reference)
/// let queries = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| 2.; 2. |], name = "x"))
/// let beta = Tensor.Create([| 0.; log 2. |], ReadOnlySpan [| 1n; 1n; 2n |])
/// let hours = [| 1.; 3. |]
///
/// let explain scale =
///     PosteriorShap.ExactFromCoefficients(spec, beta, reference, queries, scale, exposure = hours)
///
/// let rates = explain PredictionScale.Rate
/// let counts = explain PredictionScale.ExpectedCount
///
/// for row in 0 .. counts.QueryCount - 1 do
///     let rate = rates.SummarizeContribution(row, 0)
///     let count = counts.SummarizeContribution(row, 0)
///     printfn "Hours %g, rate change %.1f, count change %.1f" hours[row] rate.Mean count.Mean
/// </code>
/// </example>
public sealed class PosteriorShapResult : IContentSource
{
    private readonly string[] _names;
    private readonly double[] _weights;
    private readonly double[] _baseValues;
    private readonly double[] _predictions;
    private readonly double[] _values;

    internal PosteriorShapResult(PredictionScale scale, string[] names, int chains, int draws,
        int referenceCount, int queryCount, long evaluations, double[] weights,
        double[] baseValues, double[] predictions, double[] values)
    {
        Scale = scale;
        _names = names;
        Chains = chains;
        Draws = draws;
        ReferenceCount = referenceCount;
        QueryCount = queryCount;
        EvaluationCount = evaluations;
        _weights = weights;
        _baseValues = baseValues;
        _predictions = predictions;
        _values = values;
    }

    /// <summary>The scale shared by the starting values, predictions and contributions.
    /// For example, on the probability scale a contribution of 0.04 adds four percentage points.</summary>
    public PredictionScale Scale { get; }

    /// <summary>Always <see cref="ShapMethod.Exact"/>. All input subsets are used within
    /// each draw. Estimates across draws can still have sampling error.</summary>
    public ShapMethod Method { get; } = ShapMethod.Exact;

    /// <summary>Original input names in formula schema order. The last index of
    /// <see cref="Values"/> follows this order. A categorical input has one contribution even when
    /// several design columns encode its levels. The formula rebuilds interactions from their inputs.
    /// Interactions and the intercept have no separate entries here.</summary>
    /// <remarks>
    /// Query columns can arrive in any order. Use <c>result.InputNames.IndexOf("age")</c> to find
    /// the input called age. Check for −1 (name absent) before using the index. Names match exactly,
    /// including case.
    /// </remarks>
    public ReadOnlySpan<string> InputNames => _names;

    /// <summary>Number of chains (sequences of coefficient draws) in the source.</summary>
    public int Chains { get; }

    /// <summary>Number of draws per chain. The result has <c>Chains * Draws</c>
    /// draw positions, including those with zero weight.</summary>
    public int Draws { get; }

    /// <summary>Number of equally weighted rows in the reference group used for comparison.</summary>
    public int ReferenceCount { get; }

    /// <summary>Number of query rows, in their original order, explained at each draw.</summary>
    public int QueryCount { get; }

    /// <summary>Number of individual row predictions computed across all draws and queries.</summary>
    /// <remarks>
    /// For one query with two inputs and nine reference rows, each scored draw needs 28 predictions.
    /// The starting value and each of the two single-input comparisons use nine rows apiece. The query
    /// itself needs one prediction. A second query adds only 19 predictions if the starting value
    /// can be reused. This happens when no offset, exposure or trial count is supplied, or when
    /// predicting a rate. With no inputs, each query needs just one prediction per scored draw.
    /// Finite draws count even with zero weight. Draws skipped for nonfinite coefficients do not
    /// count, although the evaluation limit reserves room for them.
    /// </remarks>
    public long EvaluationCount { get; }

    /// <summary>Read-only weights indexed by [chain, draw]. The weights sum to one across
    /// all chains together, up to rounding. They apply to every query and input in a draw.</summary>
    /// <remarks>
    /// These weights describe how much each draw contributes to a summary. Within a draw the
    /// reference rows always have equal weight. A normalized draw weight of 0.2 gives that draw
    /// one fifth of the weight in each summary, regardless of the number of reference rows.
    /// </remarks>
    public ReadOnlyTensorSpan<double> Weights => _weights.AsReadOnlyTensorSpan([Chains, Draws]);

    /// <summary>Starting values indexed by [chain, draw, query]. Each is the mean of the
    /// reference predictions on the selected scale. The query's offset, exposure or trial count can
    /// change this mean even for the same reference rows. Rates always use unit exposure.</summary>
    public ReadOnlyTensorSpan<double> BaseValues => _baseValues.AsReadOnlyTensorSpan([Chains, Draws, QueryCount]);

    /// <summary>Model predictions indexed by [chain, draw, query]. Each uses that draw's
    /// coefficients and all the original inputs of the query. With an intercept alone, each prediction
    /// equals its starting value and <see cref="InputNames"/> is empty.</summary>
    /// <remarks>
    /// Each entry is a model output on <see cref="Scale"/>. For example, the expected number of
    /// successes in ten trials might be 6.4 even though the observed count must be a whole number.
    /// </remarks>
    public ReadOnlyTensorSpan<double> Predictions => _predictions.AsReadOnlyTensorSpan([Chains, Draws, QueryCount]);

    /// <summary>Signed changes indexed by [chain, draw, query, input]. For example,
    /// <c>Values[0, 1, 0, 2]</c> is the contribution of <c>InputNames[2]</c> to the first query in
    /// the second draw of the first chain.</summary>
    /// <example>
    /// How likely is an increase of more than five percentage points? On the probability scale,
    /// use a threshold of 0.05. Add the weights of draws above it. With equal weights this is the
    /// fraction of draws above the threshold.
    /// For a threshold of zero, <see cref="SummarizeContribution"/> already returns this probability
    /// as <see cref="PosteriorShapSummary.ProbabilityPositive"/>.
    /// <para>
    /// In C#, call <c>Changes.ProbabilityAbove(result, 0, 0, 0.05)</c> for the first query and first input.
    /// </para>
    /// <code language="csharp">
    /// using Axiotypic.MachineLearning.Bayesian;
    ///
    /// public static class Changes
    /// {
    ///     public static double ProbabilityAbove(PosteriorShapResult result, int row, int input, double threshold)
    ///     {
    ///         double probability = 0;
    ///         for (var chain = 0; chain &lt; result.Chains; chain++)
    ///         {
    ///             for (var draw = 0; draw &lt; result.Draws; draw++)
    ///             {
    ///                 var weight = result.Weights[chain, draw];
    ///                 if (weight &gt; 0 &amp;&amp; result.Values[chain, draw, row, input] &gt; threshold)
    ///                 {
    ///                     probability += weight;
    ///                 }
    ///             }
    ///         }
    ///
    ///         return probability;
    ///     }
    /// }
    /// </code>
    /// <para>
    /// In F#, call <c>probabilityAbove result 0 0 0.05</c>. Supply the indices together as one span.
    /// The first two select a weight, and all four select the contribution for the same draw.
    /// The function reuses one index array. Only the chain and draw change inside the loops.
    /// </para>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.MachineLearning.Bayesian
    ///
    /// let probabilityAbove (result: PosteriorShapResult) (row: int) (input: int) threshold =
    ///     let index = [| 0n; 0n; nativeint row; nativeint input |]
    ///     let mutable probability = 0.
    ///     for chain in 0 .. result.Chains - 1 do
    ///         index[0] &lt;- nativeint chain
    ///         for draw in 0 .. result.Draws - 1 do
    ///             index[1] &lt;- nativeint draw
    ///             let weight = result.Weights[ReadOnlySpan&lt;nativeint&gt;(index, 0, 2)]
    ///             if weight &gt; 0. &amp;&amp; result.Values[ReadOnlySpan&lt;nativeint&gt;(index)] &gt; threshold then
    ///                 probability &lt;- probability + weight
    ///     probability
    /// </code>
    /// </example>
    public ReadOnlyTensorSpan<double> Values => _values.AsReadOnlyTensorSpan([Chains, Draws, QueryCount, _names.Length]);

    /// <summary>Summarizes the mean reference prediction for one query.</summary>
    /// <param name="row">Zero-based query index, less than <see cref="QueryCount"/>.</param>
    /// <param name="level">Central probability strictly between zero and one. The default 0.95
    /// uses the 2.5th and 97.5th percentiles.</param>
    /// <returns>The weighted mean, central credible interval and probability that the starting value
    /// is positive.</returns>
    /// <remarks>First average the predictions of the reference rows equally within each draw.
    /// Then summarize those averages using the draw weights. The interval describes uncertainty in
    /// the average. For example, if two reference predictions are always 2 and 8, the average is
    /// always 5. Both interval endpoints are 5 even though the rows differ by 6.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The query index is invalid or <paramref name="level"/>
    /// is outside the open interval (0, 1).</exception>
    public PosteriorShapSummary SummarizeBaseValue(int row, double level = 0.95)
    {
        CheckRow(row);
        return PosteriorShapSummary.Calculate(_baseValues, row, QueryCount, _weights, level);
    }

    /// <summary>Summarizes the prediction for one query across coefficient draws.</summary>
    /// <param name="row">Zero-based query index, less than <see cref="QueryCount"/>.</param>
    /// <param name="level">Central probability strictly between zero and one. The default 0.95
    /// uses the 2.5th and 97.5th percentiles.</param>
    /// <returns>The weighted mean, central credible interval and probability that the model prediction
    /// is positive.</returns>
    /// <remarks>For example, on the probability scale the interval describes uncertainty about the
    /// chance of success in one trial. The mean estimates that chance. The interval excludes the random
    /// variation in outcomes of future trials. Use this method directly for the interval. Adding
    /// the lower endpoints for the starting value and contributions can combine values from
    /// different draws.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The query index is invalid or <paramref name="level"/>
    /// is outside the open interval (0, 1).</exception>
    public PosteriorShapSummary SummarizePrediction(int row, double level = 0.95)
    {
        CheckRow(row);
        return PosteriorShapSummary.Calculate(_predictions, row, QueryCount, _weights, level);
    }

    /// <summary>Summarizes one input's signed contribution to a single prediction.</summary>
    /// <param name="row">Zero-based query index, less than <see cref="QueryCount"/>.</param>
    /// <param name="input">Zero-based index into <see cref="InputNames"/>.</param>
    /// <param name="level">Central probability strictly between zero and one. The default 0.95
    /// uses the 2.5th and 97.5th percentiles.</param>
    /// <returns>The weighted mean, central credible interval and probability that the contribution
    /// is positive.</returns>
    /// <remarks>On the probability scale, multiply the mean and both endpoints by 100 to report percentage
    /// points. <see cref="PosteriorShapSummary.ProbabilityPositive"/> gives the posterior weight
    /// on changes above zero, regardless of their size. For example, 0.75 means that draws in which this
    /// input raised the prediction carry 75% of the weight. The remaining draws may lower the prediction
    /// or leave it unchanged.</remarks>
    /// <example>
    /// Pair each input name with its mean contribution and central 90% interval. The endpoints are
    /// the 5th and 95th percentiles. Read names from the result so they match the contributions even
    /// when the query columns are in a different order. In C#, call <c>Contributions.Print(result, 0)</c>
    /// for the first query.
    /// <code language="csharp">
    /// using System;
    /// using Axiotypic.MachineLearning.Bayesian;
    ///
    /// public static class Contributions
    /// {
    ///     public static void Print(PosteriorShapResult result, int row)
    ///     {
    ///         for (var i = 0; i &lt; result.InputNames.Length; i++)
    ///         {
    ///             var change = result.SummarizeContribution(row, i, level: 0.90);
    ///             Console.WriteLine($"{result.InputNames[i]} on the {result.Scale} scale {change.Mean:G4}, " +
    ///                 $"{change.IntervalKind} {change.Level:P0} interval {change.Lower:G4} to {change.Upper:G4}");
    ///         }
    ///     }
    /// }
    /// </code>
    /// In F#, <c>summaries result 0</c> returns one tuple per input for the first query. The fields are the input
    /// name and the whole summary, which keeps the level, the kind and the quantile method with the endpoints.
    /// Copy the names from the span to an array so <c>Array.mapi</c> can pass each name and its index to the function.
    /// <code language="fsharp">
    /// open Axiotypic.MachineLearning.Bayesian
    ///
    /// let summaries (result: PosteriorShapResult) (row: int) =
    ///     result.InputNames.ToArray()
    ///     |&gt; Array.mapi (fun input name -&gt;
    ///         name, result.SummarizeContribution(row, input, level = 0.90))
    /// </code>
    /// </example>
    /// <exception cref="ArgumentOutOfRangeException">Either index is invalid or <paramref name="level"/>
    /// is outside the open interval (0, 1).</exception>
    public PosteriorShapSummary SummarizeContribution(int row, int input, double level = 0.95)
    {
        CheckRow(row);
        ArgumentOutOfRangeException.ThrowIfNegative(input);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(input, _names.Length);
        return PosteriorShapSummary.Calculate(_values, row * _names.Length + input, QueryCount * _names.Length,
            _weights, level);
    }

    /// <summary>Summarizes the average size of one input's contributions across the queries, ignoring sign.</summary>
    /// <param name="input">Zero-based index into <see cref="InputNames"/>.</param>
    /// <param name="level">Central probability strictly between zero and one. The default 0.95
    /// uses the 2.5th and 97.5th percentiles.</param>
    /// <returns>The weighted mean and central credible interval of the mean absolute contribution, on
    /// <see cref="Scale"/>. <see cref="PosteriorShapSummary.ProbabilityPositive"/> is the fraction of posterior weight
    /// on draws whose computed mean absolute contribution is greater than zero.</returns>
    /// <remarks>
    /// <para>
    /// For each draw, take the absolute contribution at every query and average them with equal weight.
    /// Then summarize these averages using the draw weights. Averaging over draws first would let
    /// contributions of opposite sign cancel.
    /// </para>
    /// <para>
    /// For example, one draw with weight 0.25 gives two queries contributions of −2 and +2, and another with weight
    /// 0.75 gives them +4 and −4. The averages within the draws are 2 and 4, so the mean is 0.25 × 2 + 0.75 × 4 = 3.5.
    /// The central 50% interval runs from 2 to 4. At each query the signed means are 2.5 and −2.5.
    /// </para>
    /// <para>
    /// <see cref="ToContent"/> ranks the inputs by this mean at the default level and rounds only for display.
    /// The interval describes uncertainty in the average for this set of queries. It does not measure how much
    /// the contributions vary from query to query.
    /// </para>
    /// <para>
    /// A positive magnitude does not mean that the input raised a prediction. For direction, use
    /// <see cref="PosteriorShapSummary.ProbabilityPositive"/> from <see cref="SummarizeContribution"/>.
    /// </para>
    /// </remarks>
    /// <example>
    /// List each input with its mean magnitude and central 90% interval. In C#, call <c>Magnitudes.Print(result)</c>.
    /// <code language="csharp">
    /// using System;
    /// using Axiotypic.MachineLearning.Bayesian;
    ///
    /// public static class Magnitudes
    /// {
    ///     public static void Print(PosteriorShapResult result)
    ///     {
    ///         for (var i = 0; i &lt; result.InputNames.Length; i++)
    ///         {
    ///             var size = result.SummarizeMeanAbsoluteContribution(i, level: 0.90);
    ///             Console.WriteLine($"{result.InputNames[i]} on the {result.Scale} scale " +
    ///                 $"{size.Mean:G4} (central {size.Level:P0} interval {size.Lower:G4} to {size.Upper:G4})");
    ///         }
    ///     }
    /// }
    /// </code>
    /// In F#, <c>magnitudes result</c> returns the name and summary of each input, largest mean first.
    /// <code language="fsharp">
    /// open Axiotypic.MachineLearning.Bayesian
    ///
    /// let magnitudes (result: PosteriorShapResult) =
    ///     result.InputNames.ToArray()
    ///     |&gt; List.ofArray
    ///     |&gt; List.mapi (fun input name -&gt; name, result.SummarizeMeanAbsoluteContribution(input, level = 0.90))
    ///     |&gt; List.sortByDescending (fun (_, size) -&gt; size.Mean)
    /// </code>
    /// </example>
    /// <exception cref="ArgumentOutOfRangeException">The input index is invalid or <paramref name="level"/>
    /// is outside the open interval (0, 1).</exception>
    public PosteriorShapSummary SummarizeMeanAbsoluteContribution(int input, double level = 0.95)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(input);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(input, _names.Length);
        var stride = QueryCount * _names.Length;
        var means = new double[_weights.Length];
        for (var draw = 0; draw < means.Length; draw++)
        {
            // A draw with zero weight can hold NaN, and the summary skips it.
            if (_weights[draw] > 0)
            {
                means[draw] = ShapReport.MeanAbsolute(_values.AsSpan(draw * stride, stride), input, _names.Length);
            }
        }

        return PosteriorShapSummary.CalculateInPlace(means, _weights, level);
    }

    /// <summary>Ranks inputs by the typical size of their contributions across the queries.</summary>
    /// <param name="options">Formatting and display settings. <see cref="ContentOptions.MaxRows"/>
    /// limits how many inputs appear. Set it to null to show all inputs.</param>
    /// <returns>A table in descending order of posterior mean magnitude, with a central 95% credible
    /// interval for each magnitude. Ties keep the order in <see cref="InputNames"/>. The notes give the posterior
    /// mean of the base value if all the queries share it.</returns>
    /// <remarks>
    /// For each draw, average the absolute contributions over all queries, giving each query equal
    /// weight. Then summarize these averages using the posterior weights. For example, changes of
    /// −2 and +2 on two queries have mean magnitude 2 even though their signed mean is zero.
    /// Even for one query, taking the absolute value before averaging draws matters. Contributions
    /// of −2 and +2 in two equally weighted draws still give a mean magnitude of 2.
    /// Use <see cref="SummarizeContribution"/> to check direction for a particular query and
    /// <see cref="SummarizeMeanAbsoluteContribution"/> for the values before rounding or another level.
    /// The interval describes uncertainty in the mean magnitude for this set of queries. It does
    /// not measure how much the contributions vary from query to query. Limiting the displayed rows
    /// still requires ranking all inputs, using the stored contributions without scoring the model again.
    /// <para>
    /// The level of the interval is fixed. Its limits follow the rule in <see cref="PosteriorShapSummary.QuantileMethod"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var shown = Math.Min(_names.Length, options.MaxRows ?? _names.Length);
        var ranked = Enumerable.Range(0, _names.Length)
            .Select(i => (Name: _names[i], Summary: SummarizeMeanAbsoluteContribution(i)))
            .OrderByDescending(item => item.Summary.Mean)
            .Take(shown);
        var table = TableBlock.Create(options, ranked,
            new("Input", item => item.Name),
            new("Posterior mean", item => item.Summary.Mean),
            new("Lower", item => item.Summary.Lower),
            new("Upper", item => item.Summary.Upper));

        var digits = table.RoundedDigits;
        RichText baseline = "The base value varies between queries.";
        if (QueriesShareBaseValues())
        {
            var (baseValue, baseDigits) = ShapReport.Number(options, SummarizeBaseValue(0).Mean);
            baseline = options.Text($"The posterior mean of the base value is {baseValue}.");
            digits ??= baseDigits;
        }

        return RichContent.Create(new TableBlock(table)
        {
            Title = "Mean absolute SHAP across queries",
            Notes =
            [
                ShapReport.Description(options, Method, Scale, QueryCount, ReferenceCount),
                baseline,
                "The mean and central 95% credible interval use the posterior weights of the draws.",
                "Each limit is the first draw where the cumulative weight reaches the percentile (InvertedCdf).",
            ],
            RoundedDigits = digits,
            OmittedRows = shown < _names.Length ? new OmittedRows(shown, _names.Length - shown) : null,
        });
    }

    /// <summary>Formats the input ranking from <see cref="ToContent"/> as plain text.</summary>
    /// <returns>The table of mean absolute contributions with 95% intervals, using the invariant
    /// culture and the display limits in <see cref="ContentOptions.Default"/> (up to 20 inputs).</returns>
    public override string ToString() => TextContentWriter.Render(this);

    private bool QueriesShareBaseValues()
    {
        for (var draw = 0; draw < _weights.Length; draw++)
        {
            var values = _baseValues.AsSpan(draw * QueryCount, QueryCount);
            if (_weights[draw] > 0 && values.ContainsAnyExcept(values[0]))
            {
                return false;
            }
        }

        return true;
    }

    private void CheckRow(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, QueryCount);
    }
}
