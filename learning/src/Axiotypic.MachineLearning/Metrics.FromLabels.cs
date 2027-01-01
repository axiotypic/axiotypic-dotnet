// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

// Each name ends in FromLabels so that the original labels and their rule cannot be mistaken for the encoded labels and
// weights of the methods they call.
public static partial class Metrics
{
    /// <summary>Returns the Brier score from the original labels: the mean squared difference between each probability
    /// and 1 for the positive label or 0 for the negative label.</summary>
    /// <remarks>The result is that of <see cref="BrierScore(ReadOnlySpan{double}, ReadOnlySpan{double})"/> on the
    /// labels from <see cref="LabelRule.EncodeTargets(ReadOnlySpan{double})"/>. The threshold of the rule has no
    /// effect. In a metric for <see cref="Validation"/>, call <c>BrierScore</c> instead, because validation has already
    /// encoded the labels.</remarks>
    /// <param name="labels">Observed labels in the original coding of the rule.</param>
    /// <param name="probabilities">The probability, from 0 to 1, of the positive label in each row.</param>
    /// <param name="rule">The two labels, and which of them the probabilities are about.</param>
    /// <returns>The score, from 0 for a perfect prediction to 1.</returns>
    /// <exception cref="ArgumentException">The rule is null, there are no rows, the lengths differ, a label is outside
    /// the pair, or a probability is not between 0 and 1.</exception>
    /// <example>
    /// Here 0 is the event. The model gave it a probability of 0.8 when it happened and 0.3 when it did not.
    /// <code>
    /// using Axiotypic.MachineLearning;
    ///
    /// var failure = new LabelRule(positiveLabel: 0, negativeLabel: 1);
    /// double score = Metrics.BrierScoreFromLabels([0, 1], [0.8, 0.3], failure); // (0.2² + 0.3²) / 2 = 0.065
    /// </code>
    /// In F#, name each array before the call so that it converts to a span.
    /// <code language="fsharp">
    /// open Axiotypic.MachineLearning
    ///
    /// let failure = LabelRule(positiveLabel = 0., negativeLabel = 1.)
    /// let labels = [| 0.; 1. |]
    /// let probabilities = [| 0.8; 0.3 |]
    /// let score = Metrics.BrierScoreFromLabels(labels, probabilities, failure) // 0.065
    /// </code>
    /// </example>
    public static double BrierScoreFromLabels(ReadOnlySpan<double> labels, ReadOnlySpan<double> probabilities,
        LabelRule rule) => BrierScore(Encode(labels, rule), probabilities);

    /// <summary>Returns the weighted Brier score from the original labels.</summary>
    /// <remarks>Even rows of weight zero must have valid labels and probabilities. The threshold of the rule has no
    /// effect. In a metric for <see cref="Validation"/>, call <c>BrierScore</c> instead, because validation has already
    /// encoded the labels.</remarks>
    /// <param name="labels">Observed labels in the original coding of the rule.</param>
    /// <param name="probabilities">The probability, from 0 to 1, of the positive label in each row.</param>
    /// <param name="rule">The two labels, and which of them the probabilities are about.</param>
    /// <param name="weights">One finite weight of 0 or more for each row, with at least one above 0.</param>
    /// <returns>The score, from 0 for a perfect prediction to 1.</returns>
    /// <exception cref="ArgumentException">The rule is null, there are no rows, the lengths differ, a label is outside
    /// the pair, a probability is not between 0 and 1, or the weights are not valid.</exception>
    public static double BrierScoreFromLabels(ReadOnlySpan<double> labels, ReadOnlySpan<double> probabilities,
        LabelRule rule, ReadOnlySpan<double> weights) => BrierScore(Encode(labels, rule), probabilities, weights);

    /// <summary>Returns the log loss from the original labels: the mean of −ln(p), where p is the probability that the
    /// model gave to the label that occurred.</summary>
    /// <remarks>The result is that of <see cref="LogLoss(ReadOnlySpan{double}, ReadOnlySpan{double})"/> on the labels
    /// from <see cref="LabelRule.EncodeTargets(ReadOnlySpan{double})"/>. The threshold of the rule has no effect. In a
    /// metric for <see cref="Validation"/>, call <c>LogLoss</c> instead, because validation has already encoded the
    /// labels.</remarks>
    /// <param name="labels">Observed labels in the original coding of the rule.</param>
    /// <param name="probabilities">The probability, from 0 to 1, of the positive label in each row.</param>
    /// <param name="rule">The two labels, and which of them the probabilities are about.</param>
    /// <returns>The mean loss, which is 0 for a perfect prediction. It is infinite if the model gave the probability 0
    /// to a label that occurred.</returns>
    /// <exception cref="ArgumentException">The rule is null, there are no rows, the lengths differ, a label is outside
    /// the pair, or a probability is not between 0 and 1.</exception>
    public static double LogLossFromLabels(ReadOnlySpan<double> labels, ReadOnlySpan<double> probabilities,
        LabelRule rule) => LogLoss(Encode(labels, rule), probabilities);

    /// <summary>Returns the weighted log loss from the original labels.</summary>
    /// <remarks>Even rows of weight zero must have valid labels and probabilities. The threshold of the rule has no
    /// effect. In a metric for <see cref="Validation"/>, call <c>LogLoss</c> instead, because validation has already
    /// encoded the labels.</remarks>
    /// <param name="labels">Observed labels in the original coding of the rule.</param>
    /// <param name="probabilities">The probability, from 0 to 1, of the positive label in each row.</param>
    /// <param name="rule">The two labels, and which of them the probabilities are about.</param>
    /// <param name="weights">One finite weight of 0 or more for each row, with at least one above 0.</param>
    /// <returns>The mean loss. It is infinite if the model gave the probability 0 to a label that occurred in a row
    /// with a weight above 0.</returns>
    /// <exception cref="ArgumentException">The rule is null, there are no rows, the lengths differ, a label is outside
    /// the pair, a probability is not between 0 and 1, or the weights are not valid.</exception>
    public static double LogLossFromLabels(ReadOnlySpan<double> labels, ReadOnlySpan<double> probabilities,
        LabelRule rule, ReadOnlySpan<double> weights) => LogLoss(Encode(labels, rule), probabilities, weights);

    /// <summary>Returns the area under the ROC curve from the original labels: the chance that a row with the positive
    /// label has a higher score than one with the negative label, where an equal score counts as half.</summary>
    /// <remarks>Use <see cref="RankFromLabels(ReadOnlySpan{double}, ReadOnlySpan{double}, LabelRule)"/> to get several
    /// measures with one sort. The threshold of the rule has no effect. In a metric for <see cref="Validation"/>, call
    /// <c>AreaUnderRocCurve</c> instead, because validation has already encoded the labels.</remarks>
    /// <param name="labels">Observed labels in the original coding of the rule.</param>
    /// <param name="scores">Finite scores. Rows that are more likely to have the positive label have higher ones.</param>
    /// <param name="rule">The two labels, and which of them the scores are about.</param>
    /// <returns>The area, or NaN if all the labels are the same.</returns>
    /// <exception cref="ArgumentException">The rule is null, there are no rows, the lengths differ, a label is outside
    /// the pair, or a score is not finite.</exception>
    public static double AreaUnderRocCurveFromLabels(ReadOnlySpan<double> labels, ReadOnlySpan<double> scores,
        LabelRule rule) => RankFromLabels(labels, scores, rule).AreaUnderRocCurve;

    /// <summary>Returns the weighted area under the ROC curve from the original labels. Each pair of a positive and a
    /// negative row counts as much as the product of their weights.</summary>
    /// <remarks>Even rows of weight zero must have valid labels and scores. The threshold of the rule has no effect. In
    /// a metric for <see cref="Validation"/>, call <c>AreaUnderRocCurve</c> instead, because validation has already
    /// encoded the labels.</remarks>
    /// <param name="labels">Observed labels in the original coding of the rule.</param>
    /// <param name="scores">Finite scores. Rows that are more likely to have the positive label have higher ones.</param>
    /// <param name="rule">The two labels, and which of them the scores are about.</param>
    /// <param name="weights">One finite weight of 0 or more for each row, with at least one above 0.</param>
    /// <returns>The area, or NaN if the rows with a weight above 0 all have the same label.</returns>
    /// <exception cref="ArgumentException">The rule is null, there are no rows, the lengths differ, a label is outside
    /// the pair, a score is not finite, or the weights are not valid.</exception>
    public static double AreaUnderRocCurveFromLabels(ReadOnlySpan<double> labels, ReadOnlySpan<double> scores,
        LabelRule rule, ReadOnlySpan<double> weights) => RankFromLabels(labels, scores, rule, weights).AreaUnderRocCurve;

    /// <summary>Returns the average precision from the original labels: the mean, over the rows with the positive label,
    /// of the precision among the rows that score at least as high.</summary>
    /// <remarks>Use <see cref="RankFromLabels(ReadOnlySpan{double}, ReadOnlySpan{double}, LabelRule)"/> to get several
    /// measures with one sort. The threshold of the rule has no effect. In a metric for <see cref="Validation"/>, call
    /// <c>AveragePrecision</c> instead, because validation has already encoded the labels.</remarks>
    /// <param name="labels">Observed labels in the original coding of the rule.</param>
    /// <param name="scores">Finite scores. Rows that are more likely to have the positive label have higher ones.</param>
    /// <param name="rule">The two labels, and which of them the scores are about.</param>
    /// <returns>The average precision, or NaN if no row has the positive label.</returns>
    /// <exception cref="ArgumentException">The rule is null, there are no rows, the lengths differ, a label is outside
    /// the pair, or a score is not finite.</exception>
    public static double AveragePrecisionFromLabels(ReadOnlySpan<double> labels, ReadOnlySpan<double> scores,
        LabelRule rule) => RankFromLabels(labels, scores, rule).AveragePrecision;

    /// <summary>Returns the weighted average precision from the original labels: the weighted mean of the precision at the
    /// score of each row with the positive label, using the weight of that row.</summary>
    /// <remarks>Precision divides the positive weight selected by all the weight selected. Recall divides it by the
    /// weight of all the positive rows. Even rows of weight zero must have valid labels and scores. The threshold of
    /// the rule has no effect. In a metric for <see cref="Validation"/>, call <c>AveragePrecision</c> instead, because
    /// validation has already encoded the labels.</remarks>
    /// <param name="labels">Observed labels in the original coding of the rule.</param>
    /// <param name="scores">Finite scores. Rows that are more likely to have the positive label have higher ones.</param>
    /// <param name="rule">The two labels, and which of them the scores are about.</param>
    /// <param name="weights">One finite weight of 0 or more for each row, with at least one above 0.</param>
    /// <returns>The average precision, or NaN if no row with the positive label has a weight above 0.</returns>
    /// <exception cref="ArgumentException">The rule is null, there are no rows, the lengths differ, a label is outside
    /// the pair, a score is not finite, or the weights are not valid.</exception>
    public static double AveragePrecisionFromLabels(ReadOnlySpan<double> labels, ReadOnlySpan<double> scores,
        LabelRule rule, ReadOnlySpan<double> weights) => RankFromLabels(labels, scores, rule, weights).AveragePrecision;

    /// <summary>Sorts rows with the original labels by score once, for the areas, curves, top rows and groups of one set
    /// of scores.</summary>
    /// <remarks>In the ranking, a positive row is one with the positive label of the rule. The threshold of the rule
    /// has no effect. In a metric for <see cref="Validation"/>, call <c>Rank</c> instead, because validation has
    /// already encoded the labels.</remarks>
    /// <param name="labels">Observed labels in the original coding of the rule.</param>
    /// <param name="scores">Finite scores, such as probabilities. Rows that are more likely to have the positive label
    /// have higher ones.</param>
    /// <param name="rule">The two labels, and which of them the scores are about.</param>
    /// <exception cref="ArgumentException">The rule is null, there are no rows, the lengths differ, a label is outside
    /// the pair, or a score is not finite.</exception>
    public static ScoreRanking RankFromLabels(ReadOnlySpan<double> labels, ReadOnlySpan<double> scores, LabelRule rule)
        => Rank(Encode(labels, rule), scores);

    /// <summary>Sorts rows with the original labels by score once, for results in which some rows count for more or less
    /// than others.</summary>
    /// <remarks>The ranking leaves out rows with weight 0, but even these must have valid labels and scores. Weights of
    /// 1 can still split a row, as in
    /// <see cref="Rank(ReadOnlySpan{double}, ReadOnlySpan{double}, ReadOnlySpan{double})"/>. The threshold of the rule
    /// has no effect. In a metric for <see cref="Validation"/>, call <c>Rank</c> instead, because validation has
    /// already encoded the labels.</remarks>
    /// <param name="labels">Observed labels in the original coding of the rule.</param>
    /// <param name="scores">Finite scores, such as probabilities. Rows that are more likely to have the positive label
    /// have higher ones.</param>
    /// <param name="rule">The two labels, and which of them the scores are about.</param>
    /// <param name="weights">One finite weight of 0 or more for each row, with at least one above 0.</param>
    /// <exception cref="ArgumentException">The rule is null, there are no rows, the lengths differ, a label is outside
    /// the pair, a score is not finite, or the weights are not valid.</exception>
    public static ScoreRanking RankFromLabels(ReadOnlySpan<double> labels, ReadOnlySpan<double> scores, LabelRule rule,
        ReadOnlySpan<double> weights) => Rank(Encode(labels, rule), scores, weights);

    private static double[] Encode(ReadOnlySpan<double> labels, LabelRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return rule.EncodeTargets(labels, nameof(labels));
    }
}
