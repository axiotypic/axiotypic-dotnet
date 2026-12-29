// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Predictions and contributions in query order. The result retains no fit or input rows.</summary>
public sealed class FormulaShapResult
{
    private readonly string[] _names;
    private readonly double[] _baseValues;
    private readonly double[] _predictions;
    private readonly double[] _values;

    internal FormulaShapResult(PredictionScale output, string[] names, double[] baseValues,
        double[] predictions, double[] values, int referenceCount, long evaluationCount, long batchCount)
    {
        Output = output;
        _names = names;
        _baseValues = baseValues;
        _predictions = predictions;
        _values = values;
        ReferenceCount = referenceCount;
        EvaluationCount = evaluationCount;
        BatchCount = batchCount;
    }

    /// <summary>The scale of the base values, predictions and contributions.</summary>
    public PredictionScale Output { get; }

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
}
