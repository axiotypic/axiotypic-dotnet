// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>Linear regression with penalties on the absolute and the squared slopes, which can set slopes to zero.</summary>
/// <remarks>
/// <para>For each row, predict the intercept plus the sum of each feature times its slope. A residual is the target
/// minus this prediction. The fit minimizes half the sum of squared residuals plus <see cref="Penalty"/> times
/// (<see cref="L1Ratio"/> × the sum of absolute slopes + (1 − <see cref="L1Ratio"/>) × half the sum of squared slopes).
/// The intercept has no penalty.</para>
/// <para>With a ratio of 0 this is the loss of <see cref="RidgeRegressor"/> with the same penalty, divided by 2. With a
/// ratio of 1 it is the lasso. scikit-learn's <c>ElasticNet</c> and <c>Lasso</c> divide the squared residuals by the
/// number of rows. Multiply their penalty by that number to get the same fit.</para>
/// <para>A column with the same value in every row gets a slope of zero. If columns depend on each other, a lasso fit can
/// have many solutions. They all give the same predictions for the training rows, and this fit returns one of them.</para>
/// <para>The fit is iterative, so it is approximate. It stops once <see cref="ElasticNetRegressionModel.ErrorBound"/> is
/// at most the tolerance, and throws <see cref="InvalidOperationException"/> if it cannot get there. With a ratio of 1,
/// rounding can keep the bound above about 10⁻⁸, so a smaller tolerance can fail. The fit uses one worker and makes no
/// random choices.</para>
/// </remarks>
public sealed class ElasticNetRegressor : Regressor<ElasticNetRegressionModel>
{
    internal ElasticNetRegressor(double penalty, double l1Ratio, double tolerance, int maxIterations)
    {
        if (!double.IsFinite(penalty) || penalty <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(penalty), penalty, "The penalty must be finite and positive.");
        }

        if (!(l1Ratio >= 0 && l1Ratio <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(l1Ratio), l1Ratio, "The ratio must be from 0 to 1.");
        }

        if (!(tolerance > 0 && tolerance < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(tolerance), tolerance, "The tolerance must be between 0 and 1.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxIterations);
        Penalty = penalty;
        L1Ratio = l1Ratio;
        Tolerance = tolerance;
        MaxIterations = maxIterations;
    }

    /// <summary>Multiplier for the combined penalty on the slopes.</summary>
    public double Penalty { get; }

    /// <summary>Share of the penalty on the absolute slopes, from 0 for ridge to 1 for the lasso.</summary>
    public double L1Ratio { get; }

    /// <summary>Largest <see cref="ElasticNetRegressionModel.ErrorBound"/> that a fit accepts.</summary>
    public double Tolerance { get; }

    /// <summary>Largest number of iterations before a fit fails.</summary>
    public int MaxIterations { get; }

    /// <inheritdoc/>
    protected override ElasticNetRegressionModel FitCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, FitOptions options, CancellationToken cancellationToken)
        => ElasticNetSolver.Fit(features, targets, this, cancellationToken);
}
