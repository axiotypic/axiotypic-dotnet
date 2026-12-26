// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.Statistics;

namespace Axiotypic.Learning;

/// <summary>Ordinary least squares with an intercept, using <see cref="MultipleLinearRegression"/>.</summary>
/// <remarks>
/// The design including its intercept must have full column rank. Wide or numerically rank-deficient
/// designs raise <see cref="InvalidOperationException"/>.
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
}
