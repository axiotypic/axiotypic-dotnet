// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Content;

namespace Axiotypic.MachineLearning.Explainability;

/// <summary>Predictions and their signed contributions, in the order of the query rows.</summary>
/// <remarks>The result owns its arrays. It retains neither the model nor the caller's data.</remarks>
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

    /// <summary>Mean prediction over the supplied reference rows, on the selected scale.</summary>
    public double BaseValue { get; }

    /// <summary>One prediction per query row, on the selected scale.</summary>
    public ReadOnlySpan<double> Predictions => _predictions;

    /// <summary>Signed contributions indexed by query row and input.</summary>
    /// <remarks>
    /// Each row sums to its prediction minus the base value, up to rounding. The calculation can retain
    /// differences smaller than the spacing between doubles at <see cref="BaseValue"/>.
    /// </remarks>
    public ReadOnlyTensorSpan<double> Values => _values.AsReadOnlyTensorSpan([_predictions.Length, InputCount]);

    /// <summary>Returns the contributions for one query row in input order.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The row index is outside the predictions.</exception>
    public ReadOnlySpan<double> GetValues(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, _predictions.Length);
        return _values.AsSpan(row * InputCount, InputCount);
    }

    /// <summary>Number of inputs after grouping. Each input gets one contribution per row.</summary>
    public int InputCount => _offsets.Length - 1;

    /// <summary>Returns the zero-based column indices for this input in the supplied order.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the inputs.</exception>
    public ReadOnlySpan<int> GetColumns(int input)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(input);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(input, InputCount);
        return _columns.AsSpan(_offsets[input], _offsets[input + 1] - _offsets[input]);
    }

    /// <summary>The output whose changes the contributions measure.</summary>
    public ShapOutput Output { get; }

    /// <summary>The positive label for a classifier, or null for a regressor.</summary>
    public double? PositiveLabel { get; }

    /// <summary>The method used for every row.</summary>
    public ShapMethod Method { get; }

    /// <summary>Seed for the sampled orders, or null when the method did not sample.</summary>
    public ulong? Seed { get; }

    /// <summary>Number of order and reverse pairs per query, or zero for an exact calculation.</summary>
    public int PairCount { get; }

    /// <summary>Standard errors indexed by row and input. Empty for fewer than two sampled pairs.</summary>
    /// <remarks>
    /// Each error measures variation from sampling orders with the fitted model, query and reference held fixed.
    /// It is the sample standard deviation of the pair averages divided by the square root of the pair count.
    /// </remarks>
    public ReadOnlyTensorSpan<double> StandardErrors => _standardErrors is null
        ? default : _standardErrors.AsReadOnlyTensorSpan([_predictions.Length, InputCount]);

    /// <summary>Returns one row of standard errors, or an empty span for fewer than two sampled pairs.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The row index is outside the predictions.</exception>
    public ReadOnlySpan<double> GetStandardErrors(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, _predictions.Length);
        return _standardErrors is null ? default : _standardErrors.AsSpan(row * InputCount, InputCount);
    }

    /// <summary>Number of equally weighted reference rows.</summary>
    public int ReferenceCount { get; }

    /// <summary>Total number of rows scored, including the reference and the query rows.</summary>
    public long EvaluationCount { get; }

    /// <summary>Nodes read while scoring rows and calculating tree contributions, or zero for other methods.</summary>
    public long NodeVisits { get; }

    /// <summary>Number of calls to the model's batch predictor. A direct tree traversal makes none.</summary>
    public long BatchCount { get; }

    /// <summary>Ranks inputs by their mean absolute contribution across the explained rows, largest first.</summary>
    /// <remarks>
    /// Input numbers are zero-based. Ties keep input order. <see cref="ContentOptions.MaxRows"/> limits how
    /// many inputs appear. Each mean includes every query row, even when only one input is shown.
    /// </remarks>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var rows = _predictions.Length;
        var totals = new CompensatedTotal[InputCount];
        for (var row = 0; row < rows; row++)
        {
            var values = GetValues(row);
            for (var input = 0; input < values.Length; input++)
            {
                totals[input].Add(Math.Abs(values[input]));
            }
        }

        var shown = Math.Min(InputCount, options.MaxRows ?? InputCount);
        var ranked = totals.Select((total, input) => (Input: input, Mean: total.DivideBy(rows)))
            .OrderByDescending(item => item.Mean)
            .Take(shown);
        var table = TableBlock.Create(options, ranked,
            new("Input", item => item.Input),
            new("Mean absolute SHAP", item => item.Mean));

        // A table cell limits its digits and records whether it lost any. A sentence would show every digit.
        var baseValue = TableBlock.Create(options, [BaseValue], new ContentColumn<double>("Base value", value => value));
        List<RichText> notes =
            [options.Text($"{Method} SHAP for {rows} {(rows == 1 ? "row" : "rows")}. The base value is {baseValue.Rows[0][0]}.")];
        if (Method is ShapMethod.Permutation)
        {
            // For an error e with mean zero, the mean of |v + e| is at least |v|, by Jensen's inequality.
            notes.Add("Sampling error tends to make a mean absolute value too large.");
        }

        return RichContent.Create(new TableBlock(table)
        {
            Notes = [.. notes],
            RoundedDigits = table.RoundedDigits ?? baseValue.RoundedDigits,
            Omitted = shown < InputCount ? new OmittedRows(shown, InputCount - shown) : null,
        });
    }

    /// <summary>Writes the ranking as plain text with the invariant culture and default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
