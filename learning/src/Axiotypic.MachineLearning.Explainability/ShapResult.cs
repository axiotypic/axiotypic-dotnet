// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Content;

namespace Axiotypic.MachineLearning.Explainability;

/// <summary>Predictions and each input's contribution to the difference from the reference mean.</summary>
/// <remarks>
/// A query is a row you asked to explain. An input is a column or a group of columns that change together.
/// For each query, add its signed <see cref="Values"/> to <see cref="BaseValue"/> to recover its score in
/// <see cref="Predictions"/> up to rounding. For example, a base of 6 and contributions of 3 and -1 give 8.
/// The result owns its arrays. It retains neither the model nor the caller's data.
/// </remarks>
public sealed class ShapResult : IContentSource
{
    private readonly int[] _columns;
    private readonly int[] _offsets;
    private readonly double[] _predictions;
    private readonly double[] _values;
    private readonly double[]? _standardErrors;

    internal ShapResult(double baseValue, double[] predictions, double[] values, int[] columns, int[] offsets,
        ShapOutput output, double? positiveLabel, int referenceCount, long evaluationCount, long batchCount,
        ShapMethod method, int pairs, ulong? seed, double[]? standardErrors, long nodeVisits = 0)
    {
        BaseValue = baseValue;
        _predictions = predictions;
        _values = values;
        _columns = columns;
        _offsets = offsets;
        Output = output;
        PositiveLabel = positiveLabel;
        ReferenceCount = referenceCount;
        EvaluationCount = evaluationCount;
        BatchCount = batchCount;
        Method = method;
        NodeVisits = nodeVisits;
        PairCount = pairs;
        Seed = seed;
        _standardErrors = standardErrors;
    }

    /// <summary>Mean score over the equally weighted reference rows, shared by all queries.</summary>
    /// <remarks>Each reference row counts once, so duplicating a row gives it more influence.
    /// Changing the reference population can change the base and contributions for the same query.
    /// For a nonlinear model, the average score can differ from the score at the average features.</remarks>
    public double BaseValue { get; }

    /// <summary>One score per query in the supplied row order, on the scale given by <see cref="Output"/>.</summary>
    public ReadOnlySpan<double> Predictions => _predictions;

    /// <summary>Signed Shapley values in a matrix indexed by zero-based query row and input.</summary>
    /// <remarks>
    /// Each row has <see cref="InputCount"/> entries in column order or in the supplied group order.
    /// Positive values raise the score and negative values lower it. A positive contribution can come
    /// from a negative slope if the query value is below its reference mean.
    /// In any input order, the changes add up to the last score minus the first because intermediate
    /// scores cancel. Even sampled values therefore add up to the prediction minus the base up to
    /// rounding. The sum alone cannot tell you how accurate each estimate is.
    /// The calculation can retain differences smaller than the spacing between doubles at <see cref="BaseValue"/>.
    /// </remarks>
    public ReadOnlyTensorSpan<double> Values => _values.AsReadOnlyTensorSpan([_predictions.Length, InputCount]);

    /// <summary>Reads the signed contributions for one query without copying them.</summary>
    /// <param name="row">Zero-based index in the query matrix.</param>
    /// <returns>One signed contribution per input, in column or group order.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The row index is outside the predictions.</exception>
    public ReadOnlySpan<double> GetValues(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, _predictions.Length);
        return _values.AsSpan(row * InputCount, InputCount);
    }

    /// <summary>Number of inputs after grouping. Each input gets one contribution per row.</summary>
    public int InputCount => _offsets.Length - 1;

    /// <summary>Identifies the original columns that changed together as one input.</summary>
    /// <param name="input">Zero-based input index in <see cref="Values"/>.</param>
    /// <returns>Zero-based column indices in the supplied order, or just the input index without grouping.</returns>
    /// <example>
    /// Suppose column 0 is a measurement and columns 1 and 2 indicate two categories. Changing the
    /// indicators together avoids creating a row with both categories selected. Listing their group
    /// first makes it input 0, even though column 0 belongs to the second input.
    /// <code language="csharp">
    /// using System;
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning;
    /// using Axiotypic.MachineLearning.Explainability;
    ///
    /// var reference = Tensor.Create&lt;double&gt;([1, 1, 0, 1, 0, 1, 3, 1, 0, 3, 0, 1], [4, 3]);
    /// var rows = Tensor.Create&lt;double&gt;([3, 0, 1], [1, 3]);
    /// var model = Regressors.Ridge(1).Fit(reference, [2, 4, 6, 8]);
    /// var result = Shap.Exact(model, reference, rows, groups: [[1, 2], [0]]);
    /// for (var input = 0; input &lt; result.InputCount; input++)
    /// {
    ///     var columns = string.Join(", ", result.GetColumns(input).ToArray());
    ///     Console.WriteLine($"Input {input} (columns [{columns}]) contributes {result.GetValues(0)[input]:F2}");
    /// }
    /// </code>
    /// </example>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the inputs.</exception>
    public ReadOnlySpan<int> GetColumns(int input)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(input);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(input, InputCount);
        return _columns.AsSpan(_offsets[input], _offsets[input + 1] - _offsets[input]);
    }

    /// <summary>The output whose changes the contributions measure.</summary>
    public ShapOutput Output { get; }

    /// <summary>The label whose probability or log odds the result explains, or null for a regressor.</summary>
    /// <remarks>A classifier uses its fitted <see cref="LabelRule.PositiveLabel"/> for every query,
    /// including those it assigns to the negative label.</remarks>
    public double? PositiveLabel { get; }

    /// <summary>The method used for every row.</summary>
    public ShapMethod Method { get; }

    /// <summary>Seed for the sampled orders, or null when the method did not sample.</summary>
    public ulong? Seed { get; }

    /// <summary>Number of pairs per query, or zero for an exact calculation.</summary>
    /// <remarks>Each pair consists of one randomly chosen order and its reverse. All queries share the
    /// orders. For example, with 32 pairs and three queries this property is 32, while a progress monitor
    /// reports 96 total pairs. With a single input the method records the requested count even though
    /// the reference mean and query prediction determine the only contribution.</remarks>
    public int PairCount { get; }

    /// <summary>Estimated standard errors of <see cref="Values"/>, in the same units and row and input order.</summary>
    /// <remarks>
    /// <para>
    /// Each entry estimates how much the contribution would vary across repeated samples of orders with
    /// the fitted model, query and reference held fixed. It gives no bound on the error of a particular
    /// estimate and says nothing about how well the model predicts new observations.
    /// </para>
    /// <para>
    /// The two directions of a pair are dependent. For each input, average the changes in both directions.
    /// With k independent pairs, divide the sample standard deviation of those k averages by the square root
    /// of k. The matrix is empty for exact methods and for a single pair. A reported zero means the sampled
    /// pairs showed no variation at the precision of the calculation.
    /// </para>
    /// <para>
    /// For example, three pair averages of 0.5, 0 and 0.5 give a mean of 1/3. Their sample variance
    /// is 1/12. The standard error of their mean is the square root of (1/12) / 3, or 1/6.
    /// For a given input, using four times as many independent pairs typically halves the standard error.
    /// Since queries reuse orders, their errors can be correlated. Two individual standard errors alone
    /// cannot tell you the standard error of the difference between queries.
    /// </para>
    /// </remarks>
    public ReadOnlyTensorSpan<double> StandardErrors => _standardErrors is null
        ? default : _standardErrors.AsReadOnlyTensorSpan([_predictions.Length, InputCount]);

    /// <summary>Reads the standard errors for one query without copying them.</summary>
    /// <param name="row">Zero-based index in the query matrix.</param>
    /// <returns>One error per input in the order of <see cref="GetValues"/>, or an empty span
    /// for an exact method or a single sampled pair. Check <c>IsEmpty</c> before indexing the span.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The row index is outside the predictions.</exception>
    public ReadOnlySpan<double> GetStandardErrors(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, _predictions.Length);
        return _standardErrors is null ? default : _standardErrors.AsSpan(row * InputCount, InputCount);
    }

    /// <summary>Number of equally weighted reference rows.</summary>
    public int ReferenceCount { get; }

    /// <summary>Total number of rows scored, counting reference rows, queries and any mixed rows.</summary>
    /// <remarks>Scoring the same row more than once counts each time. See <see cref="BatchCount"/> for calls.</remarks>
    public long EvaluationCount { get; }

    /// <summary>Nodes read while scoring rows and calculating tree contributions, or zero for other methods.</summary>
    public long NodeVisits { get; }

    /// <summary>Number of calls to the model's batch predictor. A direct tree traversal makes none.</summary>
    /// <remarks>Each pass over the reference rows starts a new batch. Only the linear methods batch
    /// complete query rows together. Reducing <see cref="ShapLimits.MaxBatchRows"/> can increase this
    /// count without changing <see cref="EvaluationCount"/>.</remarks>
    public long BatchCount { get; }

    /// <summary>Averages the size of one input's contribution over the explained rows, ignoring its sign.</summary>
    /// <param name="input">Zero-based input index in <see cref="Values"/>.</param>
    /// <returns>The mean absolute contribution, on the scale given by <see cref="Output"/>.</returns>
    /// <remarks>
    /// Contributions of −2 and +2 have a mean of zero and a mean absolute value of 2. Every query row has equal
    /// weight. <see cref="ToContent"/> ranks the inputs by this value and rounds it only for display. On the
    /// probability scale, 0.04 means an average change of four percentage points in either direction.
    /// If <see cref="Method"/> is <see cref="ShapMethod.Permutation"/>, sampling error tends to make the value too
    /// large. Each call reads every query row.
    /// </remarks>
    /// <example>
    /// The fitted model is <c>y = x</c> and the reference mean is 2. The rows at 0 and 4 get contributions of −2 and +2.
    /// <code language="csharp">
    /// using System;
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning;
    /// using Axiotypic.MachineLearning.Explainability;
    ///
    /// var x = Tensor.Create&lt;double&gt;([0, 4], [2, 1]);
    /// var model = Regressors.OrdinaryLeastSquares().Fit(x, [0, 4]);
    /// var result = Shap.Linear(model, x, x);
    /// Console.WriteLine($"{result.GetMeanAbsoluteContribution(0):F1} on the {result.Output} scale"); // 2.0
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open System.Numerics.Tensors
    /// open Axiotypic.MachineLearning
    /// open Axiotypic.MachineLearning.Explainability
    ///
    /// let x = Tensor.Create([| 0.; 4. |], ReadOnlySpan [| 2n; 1n |])
    /// let model = Regressors.OrdinaryLeastSquares().Fit(x, [| 0.; 4. |])
    /// let result = Shap.Linear(model, x, x)
    /// printfn "%.1f on the %O scale" (result.GetMeanAbsoluteContribution 0) result.Output // 2.0
    /// </code>
    /// </example>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the inputs.</exception>
    public double GetMeanAbsoluteContribution(int input)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(input);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(input, InputCount);
        return ShapReport.MeanAbsolute(_values, input, InputCount);
    }

    /// <summary>Ranks inputs by their mean absolute contribution across the explained rows, largest first.</summary>
    /// <param name="options">Number formatting and display limits for the table.</param>
    /// <returns>A table of input indices and mean absolute values. The notes give the method, output scale, number of
    /// query and reference rows, base value and any positive label.</returns>
    /// <remarks>
    /// An input that adds 2 to one prediction and subtracts 4 from another has a mean absolute contribution
    /// of 3 across those two rows. Use <see cref="GetValues"/> to see the sign for a particular query.
    /// Use <see cref="GetMeanAbsoluteContribution"/> to read the values before rounding.
    /// Input numbers are zero-based. Ties keep input order. <see cref="ContentOptions.MaxRows"/> limits how
    /// many inputs appear. Each mean includes every query row. Taking absolute values can make the ranking
    /// sensitive to sampling error, especially for contributions near zero.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var shown = Math.Min(InputCount, options.MaxRows ?? InputCount);
        var ranked = Enumerable.Range(0, InputCount)
            .Select(input => (Input: input, Mean: GetMeanAbsoluteContribution(input)))
            .OrderByDescending(item => item.Mean)
            .Take(shown);
        var table = TableBlock.Create(options, ranked,
            new("Input", item => item.Input),
            new("Mean absolute SHAP", item => item.Mean));

        var (baseValue, baseDigits) = ShapReport.Number(options, BaseValue);
        List<RichText> notes =
        [
            ShapReport.Description(options, Method, Output.ToString(), _predictions.Length, ReferenceCount),
            options.Text($"The base value is {baseValue}."),
        ];
        if (PositiveLabel is { } label)
        {
            notes.Add(options.Text($"The positive label is {label}."));
        }

        if (Method is ShapMethod.Permutation)
        {
            // For an error e with mean zero, the mean of |v + e| is at least |v|, by Jensen's inequality.
            notes.Add("Sampling error tends to make a mean absolute value too large.");
        }

        return RichContent.Create(new TableBlock(table)
        {
            Notes = [.. notes],
            RoundedDigits = table.RoundedDigits ?? baseDigits,
            Omitted = shown < InputCount ? new OmittedRows(shown, InputCount - shown) : null,
        });
    }

    /// <summary>Formats the ranking from <see cref="ToContent"/> with the invariant culture and default limits.</summary>
    /// <returns>A plain text table of mean absolute contributions, largest first.</returns>
    public override string ToString() => TextContentWriter.Render(this);
}
