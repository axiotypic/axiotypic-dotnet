// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>A fitted classifier for an outcome with several declared classes, from features that are mostly zero.</summary>
/// <remarks>The probabilities and the label mean the same as in <see cref="IMulticlassClassificationModel"/>.</remarks>
public interface ISparseMulticlassClassificationModel
{
    /// <summary>Number of input features, excluding any intercept supplied by the model.</summary>
    int FeatureCount { get; }

    /// <summary>The declared classes. Their order is the order of the probability columns.</summary>
    ClassLabels Classes { get; }

    /// <summary>Returns a new matrix with one row per input row and one column per declared class.</summary>
    /// <param name="features">One row per observation, with the training columns in their original order. Unstored
    /// entries are zero.</param>
    Tensor<double> PredictProbabilities(SparseMatrix<double> features);

    /// <summary>Writes the probabilities to a buffer, one whole row after another.</summary>
    /// <param name="features">One row per observation, with the training columns in their original order. Unstored
    /// entries are zero.</param>
    /// <param name="destination">A separate buffer with exactly one element per row and class.</param>
    void PredictProbabilitiesInto(SparseMatrix<double> features, Span<double> destination);

    /// <summary>Returns the label of the class with the largest probability for each row, in input row order. The class
    /// that was declared first wins an exact tie.</summary>
    /// <param name="features">One row per observation, with the training columns in their original order. Unstored
    /// entries are zero.</param>
    string[] PredictLabels(SparseMatrix<double> features);
}
