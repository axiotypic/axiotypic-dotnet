// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.Statistics;

namespace Axiotypic.Learning;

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
    public ReadOnlySpan<double> Slopes => _predictor.Slopes;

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
