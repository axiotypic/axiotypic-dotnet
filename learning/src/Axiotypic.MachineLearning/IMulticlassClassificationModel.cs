// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>A fitted classifier for an outcome with one of several declared classes.</summary>
/// <remarks>
/// For each row it gives one probability per declared class, in the order of <see cref="Classes"/>. Each is from 0 to
/// 1, and together they add up to 1, apart from rounding. The label of a row is the class with the largest probability.
/// If several are exactly equal, the class declared first wins.
/// </remarks>
public interface IMulticlassClassificationModel
{
    /// <summary>Whether this model accepts NaN for a missing feature. The default is false. Infinities are
    /// invalid.</summary>
    bool AcceptsMissingFeatures => false;

    /// <summary>Number of input features, excluding any intercept supplied by the model.</summary>
    int FeatureCount { get; }

    /// <summary>The declared classes, which are the columns of the probabilities.</summary>
    ClassLabels Classes { get; }

    /// <summary>Returns a matrix with one row per observation and one column per declared class.</summary>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    Tensor<double> PredictProbabilities(Tensor<double> features);

    /// <summary>Writes the probabilities to a separate buffer, one whole row of the matrix after another.</summary>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <param name="destination">A separate buffer. Its length must be the number of rows times the number of classes.
    /// With three classes, the probabilities of the second row start at index 3.</param>
    void PredictProbabilitiesInto(in ReadOnlyTensorSpan<double> features, Span<double> destination);

    /// <summary>Returns the label of the most probable class of each row, in input row order.</summary>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    string[] PredictLabels(Tensor<double> features);
}
