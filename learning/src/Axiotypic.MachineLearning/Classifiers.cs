// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Creates plans for predicting which of two labels, or which of several classes, a row has.</summary>
/// <remarks>For two labels, call <c>Fit</c> with both labels present. The fitted model can return a probability for the
/// positive label or use its <see cref="LabelRule"/> to make a decision. Use probabilities to measure how confident the
/// model is and labels to count false alarms and misses. For several classes, start from <see cref="ClassLabels"/>. The
/// fitted model gives each class a probability.</remarks>
/// <example>
/// One out of four training rows is positive. The baseline assigns probability 0.25 to every new row, so the default
/// threshold of 0.5 gives label 0.
/// <code>
/// using Axiotypic.MachineLearning;
/// using System.Numerics.Tensors;
///
/// var ages = Tensor.Create(new double[] { 5, 6, 7, 8 }, [4, 1]);
/// var model = Classifiers.PositiveShare().Fit(ages, [0, 0, 1, 0]);
/// var next = Tensor.Create(new double[] { 9 }, [1, 1]);
/// double probability = model.PredictProbabilities(next)[0]; // 0.25
/// double label = model.PredictLabels(next)[0];             // 0
/// </code>
/// </example>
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

    /// <summary>Predicts the share of training rows in each class for every row, whatever its features.</summary>
    /// <remarks>Use it as a baseline for an outcome with several classes. A classifier that learns something from the
    /// features should have a lower log loss. The label it predicts is the most common class, and the class declared first
    /// if several are equally common.</remarks>
    /// <param name="classes">The classes in the order of the probability columns. Each needs a training row.</param>
    public static ClassShareClassifier ClassShares(ClassLabels classes) => new(classes);

    /// <summary>Fits logistic regression with a penalty on the squared slopes.</summary>
    /// <remarks>
    /// For each training row, take the negative natural logarithm of the probability assigned to its observed label.
    /// Confident mistakes cost the most. The fit minimizes the sum of these losses plus half the penalty times the sum
    /// of squared slopes. The intercept has no penalty. To put features on a common scale, use
    /// <see cref="Transforms.Standardize"/> for dense features or <see cref="Transforms.ScaleSparse"/> for sparse
    /// features.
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
