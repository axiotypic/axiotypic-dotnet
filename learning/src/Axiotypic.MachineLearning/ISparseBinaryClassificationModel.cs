// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>A fitted classifier for an outcome with two labels, from features that are mostly zero.</summary>
/// <remarks>The log odds, the probability and the label mean the same as in
/// <see cref="IBinaryClassificationModel"/>.</remarks>
public interface ISparseBinaryClassificationModel
{
    /// <summary>Number of input features, excluding any intercept supplied by the model.</summary>
    int FeatureCount { get; }

    /// <summary>The two labels, and the rule that picks one of them from a probability.</summary>
    LabelRule LabelRule { get; }

    /// <summary>Returns the natural logarithm of the odds of the positive label, in input row order.</summary>
    /// <remarks>For probability p the log odds are ln(p / (1 − p)). A finite score can give a probability that
    /// rounds to 0 or 1. Use this method to retain the original score.</remarks>
    /// <param name="features">One row per observation, with the training columns in their original order. Unstored
    /// entries are zero.</param>
    double[] PredictLogOdds(SparseMatrix<double> features);

    /// <summary>Writes the log odds of the positive label to a destination with one element per row.</summary>
    /// <param name="features">One row per observation, with the training columns in their original order. Unstored
    /// entries are zero.</param>
    /// <param name="destination">A separate buffer with exactly one element per row, in input order.</param>
    void PredictLogOddsInto(SparseMatrix<double> features, Span<double> destination);

    /// <summary>Returns the probability of the positive label, from 0 to 1, in input row order.</summary>
    /// <param name="features">One row per observation, with the training columns in their original order. Unstored
    /// entries are zero.</param>
    double[] PredictProbabilities(SparseMatrix<double> features);

    /// <summary>Writes the probability of the positive label to a destination with one element per row.</summary>
    /// <param name="features">One row per observation, with the training columns in their original order. Unstored
    /// entries are zero.</param>
    /// <param name="destination">A separate buffer with exactly one element per row, in input order.</param>
    void PredictProbabilitiesInto(SparseMatrix<double> features, Span<double> destination);

    /// <summary>Returns the label that the rule picks for each row, in input row order.</summary>
    /// <param name="features">One row per observation, with the training columns in their original order. Unstored
    /// entries are zero.</param>
    double[] PredictLabels(SparseMatrix<double> features);

    /// <summary>Writes the label that the rule picks to a destination with one element per row.</summary>
    /// <param name="features">One row per observation, with the training columns in their original order. Unstored
    /// entries are zero.</param>
    /// <param name="destination">A separate buffer with exactly one element per row, in input order.</param>
    void PredictLabelsInto(SparseMatrix<double> features, Span<double> destination);
}
