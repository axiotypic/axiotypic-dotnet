// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Content;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Holds the predictions and Shapley values from <see cref="FormulaShap.Exact"/> in query order.</summary>
/// <remarks>For each query, the base value plus the sum of the contributions equals the prediction up to
/// rounding. The result retains neither the fitted model nor the input rows.</remarks>
public sealed class FormulaShapResult : IContentSource
{
    private readonly string[] _names;
    private readonly double[] _baseValues;
    private readonly double[] _predictions;
    private readonly double[] _values;

    internal FormulaShapResult(PredictionScale scale, string[] names, double[] baseValues,
        double[] predictions, double[] values, int referenceCount, long evaluationCount, long batchCount)
    {
        Scale = scale;
        _names = names;
        _baseValues = baseValues;
        _predictions = predictions;
        _values = values;
        ReferenceCount = referenceCount;
        EvaluationCount = evaluationCount;
        BatchCount = batchCount;
    }

    /// <summary>Gets the common scale for base values, predictions and contributions.</summary>
    public PredictionScale Scale { get; }

    /// <summary>Gets the method used for all queries, <see cref="ShapMethod.Exact"/>.</summary>
    public ShapMethod Method { get; } = ShapMethod.Exact;

    /// <summary>Gets the number of equally weighted rows in the reference frame.</summary>
    public int ReferenceCount { get; }

    /// <summary>Gets the total number of rows scored, including mixtures of query and reference values.</summary>
    /// <remarks>With two inputs and one query, the method scores each reference row three times
    /// (neither input replaced, first only, second only) and the complete query once.</remarks>
    public long EvaluationCount { get; }

    /// <summary>Gets the number of prediction calls. Each call can score several rows.</summary>
    public long BatchCount { get; }

    /// <summary>Gets the original predictor names in fitted schema order. For example, a group variable
    /// appears once even if the formula uses several group indicators and their interactions.</summary>
    public ReadOnlySpan<string> InputNames => _names;

    /// <summary>Gets the mean reference prediction for each query, using that query's offset, exposure
    /// or trial count when applicable. Rates always use unit exposure.</summary>
    public ReadOnlySpan<double> BaseValues => _baseValues;

    /// <summary>Gets the prediction for each query on the selected scale.</summary>
    public ReadOnlySpan<double> Predictions => _predictions;

    /// <summary>Gets the contributions indexed by query row and then by position in <see cref="InputNames"/>.
    /// Positive values raise the prediction relative to its base value and negative values lower it.</summary>
    public ReadOnlyTensorSpan<double> Values => _values.AsReadOnlyTensorSpan([_predictions.Length, _names.Length]);

    /// <summary>Reads a single row of <see cref="Values"/>.</summary>
    /// <param name="row">The zero-based query index.</param>
    /// <returns>One signed contribution per original input in the order of <see cref="InputNames"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is negative or exceeds the last query index.</exception>
    public ReadOnlySpan<double> GetValues(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, _predictions.Length);
        return _values.AsSpan(row * _names.Length, _names.Length);
    }

    /// <summary>Ranks inputs by the average size of their contributions, ignoring sign.</summary>
    /// <param name="options">Display settings. <see cref="ContentOptions.MaxRows"/> limits the inputs shown.</param>
    /// <returns>A table in descending order of mean absolute contribution. Ties keep input order.
    /// A single base value appears only if every query has that value.</returns>
    /// <remarks>All queries count. Contributions of −0.2 and 0.4 give an average magnitude of 0.3.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var shown = Math.Min(_names.Length, options.MaxRows ?? _names.Length);
        var ranked = Enumerable.Range(0, _names.Length)
            .Select(i => (Name: _names[i], Mean: MeanAbsolute(_values, i, _names.Length)))
            .OrderByDescending(item => item.Mean)
            .Take(shown);
        var table = TableBlock.Create(options, ranked,
            new("Input", item => item.Name),
            new("Mean absolute SHAP", item => item.Mean));

        var digits = table.RoundedDigits;
        RichText baseline = "The base value varies between queries.";
        if (_baseValues.All(value => value == _baseValues[0]))
        {
            var cell = TableBlock.Create(options, [_baseValues[0]], new ContentColumn<double>("Base value", value => value));
            baseline = options.Text($"The base value is {cell.Rows[0][0]}.");
            digits ??= cell.RoundedDigits;
        }

        return RichContent.Create(new TableBlock(table)
        {
            Notes = [Description(options, Method, Scale, _predictions.Length, ReferenceCount), baseline],
            RoundedDigits = digits,
            Omitted = shown < _names.Length ? new OmittedRows(shown, _names.Length - shown) : null,
        });
    }

    /// <summary>Formats the input ranking with the invariant culture and default display limits.</summary>
    /// <returns>A plain text table of mean absolute contributions and notes about the comparison.</returns>
    public override string ToString() => TextContentWriter.Render(this);

    internal static RichText Description(ContentOptions options, ShapMethod method, PredictionScale scale,
        int queries, int reference) =>
        options.Text($"{method} SHAP on the {scale} scale for {queries} query {(queries == 1 ? "row" : "rows")} and {reference} reference {(reference == 1 ? "row" : "rows")}.");

    internal static double MeanAbsolute(ReadOnlySpan<double> values, int input, int inputs)
    {
        var queries = values.Length / inputs;
        var total = new CompensatedTotal();
        for (var row = 0; row < queries; row++)
        {
            total.Add(Math.Abs(values[row * inputs + input]));
        }

        return total.DivideBy(queries);
    }
}
