// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Content;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.MachineLearning.Modeling;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Bayesian;

/// <summary>Predictions and Shapley contributions for every query and coefficient draw.</summary>
/// <remarks>
/// <para>
/// For one query and draw, start with <see cref="BaseValues"/> (the mean prediction for the reference
/// rows). Add the signed contributions in <see cref="Values"/> for that query and draw to recover
/// <see cref="Predictions"/> up to rounding. For example, starting at 0.50 and adding 0.12 for age
/// and −0.03 for group gives a predicted probability of 0.59.
/// </para>
/// <para>
/// This addition also works for weighted means across draws. Use <see cref="SummarizeBaseValue"/>
/// for the starting point and <see cref="SummarizeContribution"/> for the direction and size of each
/// change. Interval endpoints can come from different draws, so use <see cref="SummarizePrediction"/>
/// to find the prediction's interval. To rank inputs by magnitude, use <see cref="ToContent"/>.
/// </para>
/// <para>
/// The result owns its arrays. All indices start at zero. The read-only views preserve the source's
/// chain and draw order, including draws with zero weight. If a zero-weight draw had a nonfinite
/// coefficient, its prediction, starting value and contributions are <see cref="double.NaN"/>.
/// All summaries ignore zero weights.
/// </para>
/// </remarks>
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
    /// itself needs one prediction. Other queries can reuse the starting value when no query measurements
    /// are needed or when predicting a rate. Finite draws count even with zero weight. Draws skipped
    /// for nonfinite coefficients do not count.
    /// </remarks>
    public long EvaluationCount { get; }

    /// <summary>Read-only weights indexed by [chain, draw]. The weights sum to one across
    /// all chains together, up to rounding. They apply to every query and input in a draw.</summary>
    public ReadOnlyTensorSpan<double> Weights => _weights.AsReadOnlyTensorSpan([Chains, Draws]);

    /// <summary>Starting values indexed by [chain, draw, query]. Each is the mean of the
    /// reference predictions on the selected scale. The query's offset, exposure or trial count can
    /// change this mean even for the same reference rows. Rates always use unit exposure.</summary>
    public ReadOnlyTensorSpan<double> BaseValues => _baseValues.AsReadOnlyTensorSpan([Chains, Draws, QueryCount]);

    /// <summary>Model predictions indexed by [chain, draw, query]. Each uses that draw's
    /// coefficients and all the original inputs of the query. With an intercept alone, each prediction
    /// equals its starting value and <see cref="InputNames"/> is empty.</summary>
    public ReadOnlyTensorSpan<double> Predictions => _predictions.AsReadOnlyTensorSpan([Chains, Draws, QueryCount]);

    /// <summary>Signed changes indexed by [chain, draw, query, input]. For example,
    /// <c>Values[0, 1, 0, 2]</c> is the contribution of <c>InputNames[2]</c> to the first query in
    /// the second draw of the first chain.</summary>
    /// <example>
    /// How likely is an increase of more than five percentage points? On the probability scale,
    /// call <c>probabilityAbove result 0 0 0.05</c> for the first query and first input. Sum the weights
    /// of draws above the threshold. With equal weights this is the fraction of draws above it.
    /// For a threshold of zero, <see cref="SummarizeContribution"/> already returns this probability
    /// as <see cref="PosteriorShapSummary.ProbabilityPositive"/>.
    /// <para>
    /// In F#, supply the indices together as one span. The first two select a weight, and all four
    /// select the contribution for the same draw. Skip zero weights before reading the contribution.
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
    /// the average. It does not describe the spread of predictions among the reference rows.</remarks>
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
    /// variation in outcomes of future trials.</remarks>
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
    /// Pair each input name with its mean contribution and central 90% interval in F#. Copy the
    /// names to an array so <c>Array.mapi</c> supplies each input's index in the correct order, even
    /// when the query columns are in a different order. The endpoints are the 5th and 95th percentiles.
    /// <code language="fsharp">
    /// open Axiotypic.MachineLearning.Bayesian
    ///
    /// let summaries (result: PosteriorShapResult) (row: int) =
    ///     result.InputNames.ToArray()
    ///     |&gt; Array.mapi (fun input name -&gt;
    ///         let change = result.SummarizeContribution(row, input, level = 0.90)
    ///         name, change.Mean, change.Lower, change.Upper)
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

    /// <summary>Ranks inputs by the typical size of their contributions across the queries.</summary>
    /// <param name="options">Formatting and display settings. <see cref="ContentOptions.MaxRows"/>
    /// limits how many inputs appear. Set it to null to show all inputs.</param>
    /// <returns>A table in descending order of posterior mean magnitude, with a central 95% credible
    /// interval for each magnitude. Ties keep the order in <see cref="InputNames"/>.</returns>
    /// <remarks>
    /// For each draw, average the absolute contributions over all queries, giving each query equal
    /// weight. Then summarize these averages using the posterior weights. For example, changes of
    /// −2 and +2 on two queries have mean magnitude 2 even though their signed mean is zero.
    /// Use <see cref="SummarizeContribution"/> to check direction for a particular query.
    /// The interval describes uncertainty in the mean magnitude for this set of queries. It does
    /// not measure how much the contributions vary from query to query. Limiting the displayed rows
    /// still requires ranking all inputs, using the stored contributions without scoring the model again.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var shown = Math.Min(_names.Length, options.MaxRows ?? _names.Length);
        var means = new double[_weights.Length];
        var ranked = Enumerable.Range(0, _names.Length)
            .Select(i => (Name: _names[i], Summary: Summarize(i)))
            .OrderByDescending(item => item.Summary.Mean)
            .Take(shown);
        var table = TableBlock.Create(options, ranked,
            new("Input", item => item.Name),
            new("Posterior mean", item => item.Summary.Mean),
            new("Lower", item => item.Summary.Lower),
            new("Upper", item => item.Summary.Upper));
        return RichContent.Create(new TableBlock(table)
        {
            Title = "Mean absolute SHAP across queries",
            Notes =
            [
                FormulaShapResult.Description(options, Method, Scale, QueryCount, ReferenceCount),
                "The mean and central 95% credible interval use the posterior weights of the draws.",
            ],
            Omitted = shown < _names.Length ? new OmittedRows(shown, _names.Length - shown) : null,
        });

        PosteriorShapSummary Summarize(int input)
        {
            var stride = QueryCount * _names.Length;
            for (var draw = 0; draw < _weights.Length; draw++)
            {
                if (_weights[draw] > 0)
                {
                    means[draw] = FormulaShapResult.MeanAbsolute(_values.AsSpan(draw * stride, stride), input, _names.Length);
                }
            }

            return PosteriorShapSummary.Calculate(means, 0, 1, _weights, 0.95);
        }
    }

    /// <summary>Formats the input ranking from <see cref="ToContent"/> as plain text.</summary>
    /// <returns>The table of mean absolute contributions with 95% intervals, using the invariant
    /// culture and the display limits in <see cref="ContentOptions.Default"/>.</returns>
    public override string ToString() => TextContentWriter.Render(this);

    private void CheckRow(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, QueryCount);
    }
}
