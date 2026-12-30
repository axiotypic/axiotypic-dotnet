// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>A fitted classifier that gives each row one probability per class.</summary>
/// <remarks>The probabilities in a row are from 0 to 1 and their sum is within 0.00001 of 1. The label follows from them.
/// It is the class with the highest probability, and the class declared first if several share it.</remarks>
public interface IMulticlassClassificationModel
{
    /// <summary>Whether this model accepts NaN for a missing feature. The default is false. Infinities are invalid.</summary>
    bool AcceptsMissingFeatures => false;

    /// <summary>Number of input features, excluding any intercept supplied by the model.</summary>
    int FeatureCount { get; }

    /// <summary>The classes in the order of the probability columns, as declared before the fit.</summary>
    ClassLabels Classes { get; }

    /// <summary>Returns a new matrix with one row per observation and one probability per class.</summary>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <returns>A matrix of shape [observation, class], with the classes in the order of <see cref="Classes"/>.</returns>
    Tensor<double> PredictProbabilities(Tensor<double> features);

    /// <summary>Writes the probabilities to a disjoint buffer of exactly rows × classes values.</summary>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <param name="destination">A separate buffer for all the probabilities, one complete row after another.</param>
    void PredictProbabilitiesInto(in ReadOnlyTensorSpan<double> features, Span<double> destination);

    /// <summary>Returns the class with the highest probability for each row, in input row order.</summary>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    string[] PredictLabels(Tensor<double> features);
}
