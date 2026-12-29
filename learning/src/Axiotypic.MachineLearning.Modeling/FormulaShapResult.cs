// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Content;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Predictions and contributions in query order. The result retains no fit or input rows.</summary>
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

    /// <summary>The scale of the base values, predictions and contributions.</summary>
    public PredictionScale Scale { get; }

    /// <summary>The method used for every query.</summary>
    public ShapMethod Method { get; } = ShapMethod.Exact;

    /// <summary>Number of equally weighted reference rows.</summary>
    public int ReferenceCount { get; }

    /// <summary>Number of rows scored across all batches.</summary>
    public long EvaluationCount { get; }

    /// <summary>Number of prediction calls.</summary>
    public long BatchCount { get; }

    /// <summary>Original input names in the order of the fitted schema.</summary>
    public ReadOnlySpan<string> InputNames => _names;

    /// <summary>Reference mean for each query with that query's offset, exposure or trial count.</summary>
    public ReadOnlySpan<double> BaseValues => _baseValues;

    /// <summary>Prediction for each query on the selected scale.</summary>
    public ReadOnlySpan<double> Predictions => _predictions;

    /// <summary>Contributions by query and original input. Each row sums to prediction minus base value up to rounding.</summary>
    public ReadOnlyTensorSpan<double> Values => _values.AsReadOnlyTensorSpan([_predictions.Length, _names.Length]);

    /// <summary>Returns one contribution per original input in the order of <see cref="InputNames"/>.</summary>
    public ReadOnlySpan<double> GetValues(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, _predictions.Length);
        return _values.AsSpan(row * _names.Length, _names.Length);
    }

    /// <summary>Ranks the original inputs by mean absolute contribution across all queries, largest first.</summary>
    /// <remarks>Ties keep input order. <see cref="ContentOptions.MaxRows"/> limits the inputs shown.
    /// A single base value appears only if every query has that value.</remarks>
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

    /// <summary>Writes the ranking as plain text with the invariant culture and default display limits.</summary>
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
