// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>A classifier for an outcome with two labels, from features that are mostly zero. It can be fitted
/// independently on each training partition.</summary>
/// <typeparam name="TModel">Type of the fitted classifier.</typeparam>
public interface ISparseBinaryClassifier<out TModel> where TModel : ISparseBinaryClassificationModel
{
    /// <summary>Whether the plan and its fitted model accept a stored NaN for a missing feature. The default is false.</summary>
    /// <remarks>Unstored entries are zeros. Infinities are always invalid, and every target must be one of the two
    /// labels.</remarks>
    bool AcceptsMissingFeatures => false;

    /// <summary>The two labels that the targets can have, and the rule that the fitted model uses to pick one.</summary>
    LabelRule LabelRule { get; }

    /// <summary>Fits a fresh model from rows of features and one label per row. Inputs are borrowed.</summary>
    /// <exception cref="ArgumentException">The data have the wrong shape, a feature is not valid, a target is not one of
    /// the two labels, or all the targets have the same label.</exception>
    TModel Fit(SparseMatrix<double> features, ReadOnlySpan<double> targets, FitOptions? options = null,
        CancellationToken cancellationToken = default);
}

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
    /// <remarks>They are infinite if the model gives a probability of exactly 0 or 1.</remarks>
    double[] PredictLogOdds(SparseMatrix<double> features);

    /// <summary>Writes the log odds of the positive label to a destination with one element per row.</summary>
    void PredictLogOddsInto(SparseMatrix<double> features, Span<double> destination);

    /// <summary>Returns the probability of the positive label, from 0 to 1, in input row order.</summary>
    double[] PredictProbabilities(SparseMatrix<double> features);

    /// <summary>Writes the probability of the positive label to a destination with one element per row.</summary>
    void PredictProbabilitiesInto(SparseMatrix<double> features, Span<double> destination);

    /// <summary>Returns the label that the rule picks for each row, in input row order.</summary>
    double[] PredictLabels(SparseMatrix<double> features);

    /// <summary>Writes the label that the rule picks to a destination with one element per row.</summary>
    void PredictLabelsInto(SparseMatrix<double> features, Span<double> destination);
}
