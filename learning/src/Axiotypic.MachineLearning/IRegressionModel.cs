// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>A fitted predictor for one real-valued response per row.</summary>
public interface IRegressionModel
{
    /// <summary>Whether this model accepts NaN for a missing feature. The default is false. Infinities are invalid.</summary>
    bool AcceptsMissingFeatures => false;

    /// <summary>Number of input features, excluding any intercept supplied by the model.</summary>
    int FeatureCount { get; }

    /// <summary>Returns predictions in input row order.</summary>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <exception cref="ArgumentException">The features have the wrong shape, or a value is not valid.</exception>
    /// <exception cref="OverflowException">A prediction is outside the finite double range.</exception>
    double[] Predict(Tensor<double> features);

    /// <summary>Writes one prediction per row to a disjoint destination of exactly that length.</summary>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <param name="destination">A separate buffer with exactly one element per row, in input order.</param>
    /// <exception cref="ArgumentException">The features or the destination have the wrong shape, they overlap, or a
    /// value is not valid.</exception>
    /// <exception cref="OverflowException">A prediction is outside the finite double range.</exception>
    void PredictInto(in ReadOnlyTensorSpan<double> features, Span<double> destination);
}
