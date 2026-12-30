// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>A fitted classifier for an outcome with two labels.</summary>
/// <remarks>
/// For each row it gives the log odds, the probability and the label. The log odds are the raw score of the model. They
/// can be any number, and zero means that both labels are equally likely. The probability is
/// <c>1 / (1 + exp(-logOdds))</c>. The label follows from the probability by the <see cref="LabelRule"/>.
/// </remarks>
public interface IBinaryClassificationModel
{
    /// <summary>Whether this model accepts NaN for a missing feature. The default is false. Infinities are invalid.</summary>
    bool AcceptsMissingFeatures => false;

    /// <summary>Number of input features, excluding any intercept supplied by the model.</summary>
    int FeatureCount { get; }

    /// <summary>The two labels, and the rule that picks one of them from a probability.</summary>
    LabelRule LabelRule { get; }

    /// <summary>Returns the natural logarithm of the odds of the positive label, in input row order.</summary>
    /// <remarks>For probability p the log odds are ln(p / (1 − p)). A finite score can give a probability that
    /// rounds to 0 or 1. Use this method to retain the original score.</remarks>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    double[] PredictLogOdds(Tensor<double> features);

    /// <summary>Writes the log odds of the positive label to a disjoint destination with one element per row.</summary>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <param name="destination">A separate buffer with exactly one element per row, in input order.</param>
    void PredictLogOddsInto(in ReadOnlyTensorSpan<double> features, Span<double> destination);

    /// <summary>Returns the probability of the positive label, from 0 to 1, in input row order.</summary>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    double[] PredictProbabilities(Tensor<double> features);

    /// <summary>Writes the probability of the positive label to a disjoint destination with one element per row.</summary>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <param name="destination">A separate buffer with exactly one element per row, in input order.</param>
    void PredictProbabilitiesInto(in ReadOnlyTensorSpan<double> features, Span<double> destination);

    /// <summary>Returns the label that the rule picks for each row, in input row order.</summary>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    double[] PredictLabels(Tensor<double> features);

    /// <summary>Writes the label that the rule picks to a disjoint destination with one element per row.</summary>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <param name="destination">A separate buffer with exactly one element per row, in input order.</param>
    void PredictLabelsInto(in ReadOnlyTensorSpan<double> features, Span<double> destination);
}
