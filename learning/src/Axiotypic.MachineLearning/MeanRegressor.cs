// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>Fits a constant baseline from the arithmetic mean of the training targets.</summary>
/// <remarks>With weights, it uses the weighted mean Σwy / Σw.</remarks>
public sealed class MeanRegressor : Regressor<MeanRegressionModel>
{
    internal MeanRegressor()
    {
    }

    /// <inheritdoc/>
    protected override MeanRegressionModel FitCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, FitOptions options, CancellationToken cancellationToken)
        => new(checked((int)features.Lengths[1]), TrainingMean.Compute(targets).Mean);

    /// <inheritdoc/>
    public override bool AcceptsWeights => true;

    /// <inheritdoc/>
    protected override MeanRegressionModel FitWeightedCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
        => new(checked((int)features.Lengths[1]), WeightedMoments.Mean(targets, weights).Mean);
}
