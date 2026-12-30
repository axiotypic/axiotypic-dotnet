// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

public static partial class Metrics
{
    /// <summary>Counts correct decisions, false alarms and misses from observed and predicted labels.</summary>
    /// <remarks>Both inputs use the original labels in <paramref name="rule"/>. Its threshold has no effect.</remarks>
    /// <param name="labels">Observed labels in the original coding of the rule.</param>
    /// <param name="predictedLabels">One predicted label per observation, using the same two labels.</param>
    /// <param name="rule">Specifies which of the two labels counts as positive.</param>
    /// <returns>Counts and weights for each combination of actual and predicted labels.</returns>
    /// <exception cref="ArgumentException">The rule is null, the inputs are empty or differ in length,
    /// or a label is outside the pair.</exception>
    public static ConfusionMatrix DecisionsFromLabels(ReadOnlySpan<double> labels, ReadOnlySpan<double> predictedLabels,
        LabelRule rule) => new(CountDecisions(labels, predictedLabels, [], rule, null));

    /// <summary>Counts decisions from original labels and sums the row weights for each outcome.</summary>
    /// <remarks>Every weight must be finite and nonnegative, with at least one positive weight.
    /// The threshold does not apply to labels. Even rows of weight zero must have valid labels.</remarks>
    /// <param name="labels">Observed labels in the original coding of the rule.</param>
    /// <param name="predictedLabels">One predicted label per observation, using the same two labels.</param>
    /// <param name="rule">Specifies which of the two labels counts as positive.</param>
    /// <param name="weights">One finite, nonnegative weight per row, with at least one positive weight.</param>
    /// <returns>Counts and weights for each combination of actual and predicted labels.</returns>
    /// <exception cref="ArgumentException">The rule is null, the inputs are empty or differ in length,
    /// or a label or weight is invalid.</exception>
    public static ConfusionMatrix DecisionsFromLabels(ReadOnlySpan<double> labels, ReadOnlySpan<double> predictedLabels,
        LabelRule rule, ReadOnlySpan<double> weights)
    {
        CheckWeights(weights, labels);
        return new ConfusionMatrix(CountDecisions(labels, predictedLabels, weights, rule, null));
    }

    /// <summary>Applies the rule to probabilities of its positive label and counts the decisions.</summary>
    /// <remarks>Supply the original observed labels. The rule decides how to count ties.</remarks>
    /// <param name="labels">Observed labels in the original coding of the rule.</param>
    /// <param name="probabilities">Probability of the positive label for each observation, in [0, 1].</param>
    /// <param name="rule">The two labels, decision threshold and treatment of ties.</param>
    /// <returns>Counts and weights for each combination of actual and predicted labels.</returns>
    /// <exception cref="ArgumentException">The rule is null, the inputs are empty or differ in length,
    /// a label is outside the pair or a probability is outside [0, 1].</exception>
    public static ConfusionMatrix DecisionsFromProbabilities(ReadOnlySpan<double> labels,
        ReadOnlySpan<double> probabilities, LabelRule rule) => new(CountDecisions(labels, probabilities, [], rule, rule));

    /// <summary>Counts decisions from probabilities and sums the row weights for each outcome.</summary>
    /// <remarks>Supply the original observed labels and probabilities of the positive label.
    /// Every weight must be finite and nonnegative, with at least one positive weight.
    /// Even rows of weight zero must have valid labels and probabilities.</remarks>
    /// <param name="labels">Observed labels in the original coding of the rule.</param>
    /// <param name="probabilities">Probability of the positive label for each observation, in [0, 1].</param>
    /// <param name="rule">The two labels, decision threshold and treatment of ties.</param>
    /// <param name="weights">One finite, nonnegative weight per row, with at least one positive weight.</param>
    /// <returns>Counts and weights for each combination of actual and predicted labels.</returns>
    /// <exception cref="ArgumentException">The rule is null, the inputs are empty or differ in length,
    /// or a label, probability or weight is invalid.</exception>
    public static ConfusionMatrix DecisionsFromProbabilities(ReadOnlySpan<double> labels,
        ReadOnlySpan<double> probabilities, LabelRule rule, ReadOnlySpan<double> weights)
    {
        CheckWeights(weights, labels);
        return new ConfusionMatrix(CountDecisions(labels, probabilities, weights, rule, rule));
    }

    // Without rows, leave the error to CountDecisions, which names the labels.
    private static void CheckWeights(ReadOnlySpan<double> weights, ReadOnlySpan<double> labels)
    {
        if (!labels.IsEmpty)
        {
            RowWeights.Check(weights, labels.Length);
        }
    }

    // Validation has already encoded the observed labels as 0 and 1. The probability threshold and tie
    // rule still apply unchanged. Direct calls use the original label pair for both inputs.
    internal static ConfusionMatrix.Counts CountDecisions(ReadOnlySpan<double> labels, ReadOnlySpan<double> predictions,
        ReadOnlySpan<double> weights, LabelRule rule, LabelRule? probabilityRule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (labels.IsEmpty)
        {
            throw new ArgumentException("At least one row is required.", nameof(labels));
        }

        var parameter = probabilityRule is null ? "predictedLabels" : "probabilities";
        if (predictions.Length != labels.Length)
        {
            throw new ArgumentException("Supply one prediction for each label.", parameter);
        }

        var hits = new ConfusionMatrix.Cell();
        var alarms = new ConfusionMatrix.Cell();
        var correctNegatives = new ConfusionMatrix.Cell();
        var misses = new ConfusionMatrix.Cell();
        for (var i = 0; i < labels.Length; i++)
        {
            var actual = Positive(labels[i], i, nameof(labels));
            var prediction = predictions[i];
            bool positive;
            if (probabilityRule is null)
            {
                positive = Positive(prediction, i, parameter);
            }
            else
            {
                CheckProbability(prediction, i, parameter);
                positive = probabilityRule.IsPositive(prediction);
            }

            var weight = weights.IsEmpty ? 1 : weights[i];
            if (actual)
            {
                (positive ? ref hits : ref misses).Add(weight);
            }
            else
            {
                (positive ? ref alarms : ref correctNegatives).Add(weight);
            }
        }

        return new ConfusionMatrix.Counts(hits, alarms, correctNegatives, misses);

        bool Positive(double label, int row, string parameter)
        {
            if (label != rule.PositiveLabel && label != rule.NegativeLabel)
            {
                throw new ArgumentException($"The label at row {row} must be one of the two labels in the rule.", parameter);
            }

            return label == rule.PositiveLabel;
        }
    }
}
