// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>A fitted elastic net or lasso predictor on the feature scale supplied to the estimator.</summary>
/// <remarks>It owns its state, so several threads can predict at once. It keeps no training rows.</remarks>
public sealed class ElasticNetRegressionModel : RegressionModel
{
    private readonly CenteredLinearFunction _function;

    internal ElasticNetRegressionModel(CenteredLinearFunction function, ElasticNetRegressor settings, int iterations,
        double errorBound) : base(function.Slopes.Length)
    {
        if (!double.IsFinite(function.Intercept))
        {
            throw new OverflowException("The intercept is outside the finite double range.");
        }

        _function = function;
        Penalty = settings.Penalty;
        L1Ratio = settings.L1Ratio;
        Iterations = iterations;
        ErrorBound = errorBound;
    }

    /// <summary>Estimated response when all input features are zero.</summary>
    public double Intercept => _function.Intercept;

    /// <summary>Slopes in input column order, on the transformed scale when fitted after a transform.</summary>
    /// <remarks>Holding other features fixed, increasing a feature by one adds its slope to the prediction. A slope of
    /// exactly zero leaves the feature out. That does not show that the feature is unrelated to the target. If two features
    /// carry almost the same information, the fit can keep either one.</remarks>
    public ReadOnlySpan<double> Slopes => _function.Slopes;

    /// <summary>Multiplier used for the combined penalty on the slopes.</summary>
    public double Penalty { get; }

    /// <summary>Share of the penalty that was on the absolute slopes.</summary>
    public double L1Ratio { get; }

    /// <summary>Number of iterations that the fit took. Each one updates a set of slopes once.</summary>
    public int Iterations { get; }

    /// <summary>Upper bound on the distance from the exact fit, relative to the spread of the targets.</summary>
    /// <remarks>
    /// Take the differences between this model's predictions for the training rows and those of the exact fit. Their
    /// root mean square is at most this bound times the population standard deviation of the targets. The bound comes
    /// from a lower limit on the loss. It does not include the rounding error in its own calculation or in a prediction.
    /// </remarks>
    public double ErrorBound { get; }

    /// <inheritdoc/>
    protected override void PredictCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        double[]? buffer = null;
        for (var row = 0; row < destination.Length; row++)
        {
            destination[row] = _function.Evaluate(DenseData.ReadRow(features, row, ref buffer));
        }
    }
}
