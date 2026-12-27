// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Learning;

/// <summary>A fitted predictor for one real-valued response per row.</summary>
public interface IRegressionModel
{
    /// <summary>Whether this model accepts NaN for a missing feature. The default is false. Infinities are invalid.</summary>
    bool AcceptsMissingFeatures => false;

    /// <summary>Number of input features, excluding any intercept supplied by the model.</summary>
    int FeatureCount { get; }

    /// <summary>Returns predictions in input row order.</summary>
    double[] Predict(Tensor<double> features);

    /// <summary>Writes one prediction per row to a disjoint destination of exactly that length.</summary>
    void PredictInto(in ReadOnlyTensorSpan<double> features, Span<double> destination);
}
