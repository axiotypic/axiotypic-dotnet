// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics;

namespace Axiotypic.MachineLearning;

/// <summary>Ordinary least squares with an intercept, using <see cref="MultipleLinearRegression"/>.</summary>
/// <remarks>
/// <para>The residual in a row is the target minus the prediction. The fit chooses an intercept and slopes to minimize
/// the sum of squared residuals. With weights, multiply each squared residual by its row weight before adding. Scaling
/// all weights by the same positive factor leaves the solution unchanged.</para>
/// <para>For a unique solution, no column can be a linear combination of the others. This includes the column of ones
/// for the intercept. For example, a constant feature duplicates the intercept's role. The fit throws
/// <see cref="InvalidOperationException"/> if there are too few rows or if the columns are numerically
/// dependent.</para>
/// <para>If the coefficients depend on rows whose weights are more than about 10²⁴ times smaller than others, they can
/// lose accuracy, or the solver can treat the columns as dependent.</para>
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
