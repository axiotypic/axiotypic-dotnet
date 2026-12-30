// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Statistics;

namespace Axiotypic.MachineLearning;

/// <summary>A fitted ordinary least squares predictor on the feature scale supplied to the estimator.</summary>
public sealed class OrdinaryLeastSquaresRegressionModel : RegressionModel
{
    private readonly MultipleLinearRegressionPredictor _predictor;

    internal OrdinaryLeastSquaresRegressionModel(MultipleLinearRegressionPredictor predictor)
        : base(predictor.Slopes.Length)
    {
        _predictor = predictor;
    }

    internal MultipleLinearRegressionPredictor Predictor => _predictor;

    /// <summary>Estimated response when all input features are zero.</summary>
    public double Intercept => _predictor.Intercept;

    /// <summary>Slopes in input column order, on the transformed scale when fitted after a transform.</summary>
    /// <remarks>Holding other features fixed, increasing a feature by one adds its slope to the prediction. After
    /// scaling, one unit here corresponds to one training scale in the original column.</remarks>
    public ReadOnlySpan<double> Slopes => _predictor.Slopes;

    internal bool HasNonzeroSlope(int column) => _predictor.ExactSlope(column).Sign != 0;

    // When a slope rounds to zero or a subnormal, keep the scaled weights through the entire group.
    internal double GroupEffect(in ReadOnlyTensorSpan<double> features, int row, ReadOnlySpan<int> columns,
        ReadOnlySpan<(double Center, double Remainder)> means)
    {
        var sum = new ExactProductSum();
        foreach (var column in columns)
        {
            var (center, remainder) = means[column];
            var delta = ExactProductSum.Difference(features[row, column], center);
            delta.AddProduct(-1, remainder);
            delta.Multiply(_predictor.ExactSlope(column));
            sum.Add(delta);
        }

        return sum.GetSum();
    }

    /// <inheritdoc/>
    protected override void PredictCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        double[]? buffer = null;
        for (var i = 0; i < destination.Length; i++)
        {
            destination[i] = _predictor.Predict(DenseData.ReadRow(features, i, ref buffer));
        }
    }
}
