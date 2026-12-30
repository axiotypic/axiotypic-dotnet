// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>A fitted ridge predictor on the feature scale supplied to the estimator.</summary>
public sealed class RidgeRegressionModel : RegressionModel
{
    private readonly RidgeCoefficients? _coefficients;
    private readonly double[]? _expandedSlopes;

    internal RidgeRegressionModel(RidgeCoefficients coefficients, double penalty, bool penalizeIntercept)
        : base(coefficients.Slopes.Length)
    {
        _coefficients = coefficients;
        Intercept = coefficients.Intercept;
        Penalty = penalty;
        PenalizeIntercept = penalizeIntercept;
    }

    internal RidgeRegressionModel(double mean, double penalty, int featureCount)
        : base(featureCount)
    {
        _expandedSlopes = new double[featureCount];
        Intercept = mean;
        Penalty = penalty;
    }

    // Null if the model predicts the training mean for every row.
    internal RidgeCoefficients? Coefficients => _coefficients;

    /// <summary>Estimated response when all input features are zero.</summary>
    public double Intercept { get; }

    /// <summary>Slopes in input column order, on the transformed scale when fitted after a transform.</summary>
    /// <remarks>Holding other features fixed, increasing a feature by one adds its slope to the prediction. After
    /// scaling, one unit here corresponds to one training scale in the original column.</remarks>
    public ReadOnlySpan<double> Slopes =>
        _coefficients is not null ? _coefficients.Slopes : _expandedSlopes;

    /// <summary>Multiplier used for the sum of squared penalized coefficients.</summary>
    public double Penalty { get; }

    /// <summary>Whether the penalty included the squared intercept.</summary>
    public bool PenalizeIntercept { get; }

    /// <inheritdoc/>
    protected override void PredictCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        if (_coefficients is not null)
        {
            _coefficients.Predict(features, destination);
            return;
        }

        destination.Fill(Intercept);
    }
}
