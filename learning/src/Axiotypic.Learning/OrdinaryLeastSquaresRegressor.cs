// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.Statistics;

namespace Axiotypic.Learning;

/// <summary>Ordinary least squares with an intercept, using <see cref="MultipleLinearRegression"/>.</summary>
/// <remarks>
/// The design including its intercept must have full column rank. Wide or numerically rank-deficient
/// designs raise <see cref="InvalidOperationException"/>.
/// <para>
/// A fit with weights minimizes the weighted sum of squared residuals, Σw(y − b − xᵀβ)². Multiplying every weight by the
/// same number does not change it. If the coefficients depend on rows whose weights are more than about 10²⁴ times
/// smaller than others, they can lose accuracy, or the design can count as rank-deficient.
/// </para>
/// </remarks>
public sealed class OrdinaryLeastSquaresRegressor : Regressor<OrdinaryLeastSquaresRegressionModel>
{
    internal OrdinaryLeastSquaresRegressor()
    {
    }

    /// <inheritdoc/>
    protected override OrdinaryLeastSquaresRegressionModel FitCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, FitOptions options, CancellationToken cancellationToken)
        => new(MultipleLinearRegression.FitPredictor(features, targets));

    /// <inheritdoc/>
    public override bool AcceptsWeights => true;

    /// <inheritdoc/>
    protected override OrdinaryLeastSquaresRegressionModel FitWeightedCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
        => new(new WeightedLeastSquares(features, null, weights, null, [], cancellationToken).FitPredictor(targets));
}
