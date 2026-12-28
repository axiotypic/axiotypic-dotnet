// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>A constant predictor that returns the training target mean for every observation.</summary>
public sealed class MeanRegressionModel : RegressionModel
{
    internal MeanRegressionModel(int featureCount, double mean) : base(featureCount)
    {
        Mean = mean;
    }

    /// <summary>Arithmetic mean of the training targets, or their weighted mean after a fit with weights.</summary>
    public double Mean { get; }

    /// <inheritdoc/>
    protected override void PredictCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
        => destination.Fill(Mean);
}
