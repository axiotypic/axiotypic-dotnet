// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Configures classifiers.</summary>
public static class Classifiers
{
    /// <summary>Predicts the share of training rows with the positive label for every row, whatever its features.</summary>
    /// <remarks>
    /// Use it as a baseline. A classifier that learns something from the features should score better. It fits dense and
    /// sparse features.
    /// </remarks>
    /// <param name="labelRule">The two labels, the threshold and what happens at a tie, or null for the labels 1 and 0 and
    /// a threshold of 0.5.</param>
    public static PositiveShareClassifier PositiveShare(LabelRule? labelRule = null) => new(labelRule);

    /// <summary>Fits logistic regression with a penalty on the squared slopes.</summary>
    /// <remarks>
    /// The fit minimizes the summed log loss plus half the penalty times the sum of squared slopes. The intercept has no
    /// penalty. This is the scale of <c>alpha</c> in scikit-learn, whose older parameter <c>C</c> is one divided by it.
    /// The effect of a penalty depends on the units of the features, so put them on one scale first, as with
    /// <see cref="Transforms.Standardize"/>. It fits dense and sparse features.
    /// </remarks>
    /// <param name="penalty">Positive finite multiplier for half the sum of squared slopes. It keeps the slopes finite
    /// even if a line separates the two labels perfectly.</param>
    /// <param name="labelRule">The two labels, the threshold and what happens at a tie, or null for the labels 1 and 0 and
    /// a threshold of 0.5.</param>
    /// <param name="tolerance">Largest error to accept, between 0 and 1. The fit stops once
    /// <see cref="LogisticClassificationModel.ErrorBound"/> is no larger.</param>
    /// <param name="maxIterations">Largest number of iterations. A fit that needs more throws an exception.</param>
    /// <exception cref="ArgumentOutOfRangeException">The penalty is nonpositive or nonfinite, the tolerance is not
    /// between 0 and 1, or the iteration limit is not positive.</exception>
    public static LogisticClassifier Logistic(double penalty, LabelRule? labelRule = null, double tolerance = 1e-8,
        int maxIterations = 10_000) => new(penalty, labelRule, tolerance, maxIterations);
}
