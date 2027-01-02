// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

public static partial class Metrics
{
    /// <summary>
    /// Returns the area under the ROC curve: the chance that a positive row has a higher score than a negative one,
    /// where an equal score counts as half.
    /// </summary>
    /// <remarks>
    /// The receiver operating characteristic (ROC) curve plots the fraction of positives detected against the fraction
    /// of negatives flagged by mistake. The area is 1 for perfect ordering and 0.5 if every score is tied and both
    /// labels occur. Use <see cref="Rank(ReadOnlySpan{double}, ReadOnlySpan{double})"/> to get several measures with
    /// one sort.
    /// </remarks>
    /// <param name="labels">1 for each positive row and 0 for each negative one.</param>
    /// <param name="scores">Finite scores. Rows that are more likely to be positive have higher ones.</param>
    /// <returns>The area, or NaN if all the labels are the same.</returns>
    /// <exception cref="ArgumentException">There are no rows, the lengths differ, a label is not 0 or 1, or a score is
    /// not finite.</exception>
    public static double AreaUnderRocCurve(ReadOnlySpan<double> labels, ReadOnlySpan<double> scores)
        => Rank(labels, scores).AreaUnderRocCurve;

    /// <summary>
    /// Returns the weighted area under the ROC curve. Each pair of a positive and a negative row counts as much as the
    /// product of their weights.
    /// </summary>
    /// <param name="labels">1 for each positive row and 0 for each negative one.</param>
    /// <param name="scores">Finite scores. Rows that are more likely to be positive have higher ones.</param>
    /// <param name="weights">One finite weight of 0 or more for each row, with at least one above 0.</param>
    /// <returns>The area, or NaN if the rows with a weight above 0 all have the same label.</returns>
    /// <exception cref="ArgumentException">There are no rows, the lengths differ, a label is not 0 or 1, a score is not
    /// finite, or the weights are not valid.</exception>
    public static double AreaUnderRocCurve(ReadOnlySpan<double> labels, ReadOnlySpan<double> scores,
        ReadOnlySpan<double> weights) => Rank(labels, scores, weights).AreaUnderRocCurve;

    /// <summary>
    /// Returns the average precision: the mean, over the positive rows, of the precision among the rows that score at
    /// least as high.
    /// </summary>
    /// <remarks>
    /// Precision is the fraction of the selected rows that are positive. Recall is the fraction of all positive rows
    /// selected. Lower the threshold one distinct score at a time. Each step contributes its precision times the
    /// increase in recall. Tied rows enter together. If every score is equal and there is a positive row, the result is
    /// the positive fraction of the sample.
    /// </remarks>
    /// <param name="labels">1 for each positive row and 0 for each negative one.</param>
    /// <param name="scores">Finite scores. Rows that are more likely to be positive have higher ones.</param>
    /// <returns>The average precision, or NaN if no row is positive.</returns>
    /// <exception cref="ArgumentException">There are no rows, the lengths differ, a label is not 0 or 1, or a score is
    /// not finite.</exception>
    public static double AveragePrecision(ReadOnlySpan<double> labels, ReadOnlySpan<double> scores)
        => Rank(labels, scores).AveragePrecision;

    /// <summary>
    /// Returns the weighted average precision: the weighted mean of the precision at the score of each positive row, using
    /// the weight of that row.
    /// </summary>
    /// <remarks>
    /// Precision divides the positive weight selected by all the weight selected. Recall divides it by the weight of all
    /// the positive rows.
    /// </remarks>
    /// <param name="labels">1 for each positive row and 0 for each negative one.</param>
    /// <param name="scores">Finite scores. Rows that are more likely to be positive have higher ones.</param>
    /// <param name="weights">One finite weight of 0 or more for each row, with at least one above 0.</param>
    /// <returns>The average precision, or NaN if no positive row has a weight above 0.</returns>
    /// <exception cref="ArgumentException">There are no rows, the lengths differ, a label is not 0 or 1, a score is not
    /// finite, or the weights are not valid.</exception>
    public static double AveragePrecision(ReadOnlySpan<double> labels, ReadOnlySpan<double> scores,
        ReadOnlySpan<double> weights) => Rank(labels, scores, weights).AveragePrecision;

    /// <summary>
    /// Returns the log loss: the mean of −ln(p), where p is the probability that the model gave to the outcome that
    /// occurred.
    /// </summary>
    /// <param name="labels">1 for each positive row and 0 for each negative one.</param>
    /// <param name="probabilities">The probability, from 0 to 1, that each row is positive.</param>
    /// <returns>
    /// The mean loss, which is 0 for a perfect prediction. It is infinite if the model gave the probability 0 to an
    /// outcome that occurred. The probabilities are never moved away from 0 or 1 to avoid that.
    /// </returns>
    /// <exception cref="ArgumentException">There are no rows, the lengths differ, a label is not 0 or 1, or a
    /// probability is not between 0 and 1.</exception>
    public static double LogLoss(ReadOnlySpan<double> labels, ReadOnlySpan<double> probabilities)
    {
        CheckProbabilities(labels, probabilities);
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        for (var i = 0; i < labels.Length; i++)
        {
            var loss = Loss(labels[i], probabilities[i]);
            if (double.IsInfinity(loss))
            {
                return double.PositiveInfinity;
            }

            sum.Add(loss);
        }

        return sum.GetSum() / labels.Length;
    }

    /// <summary>Returns the weighted log loss: the weighted mean of −ln(p), where p is the probability that the model gave
    /// to the outcome that occurred.</summary>
    /// <param name="labels">1 for each positive row and 0 for each negative one.</param>
    /// <param name="probabilities">The probability, from 0 to 1, that each row is positive.</param>
    /// <param name="weights">One finite weight of 0 or more for each row, with at least one above 0.</param>
    /// <returns>The mean loss. It is infinite if the model gave the probability 0 to an outcome that occurred in a row
    /// with a weight above 0.</returns>
    /// <exception cref="ArgumentException">There are no rows, the lengths differ, a label is not 0 or 1, a probability is
    /// not between 0 and 1, or the weights are not valid.</exception>
    public static double LogLoss(ReadOnlySpan<double> labels, ReadOnlySpan<double> probabilities,
        ReadOnlySpan<double> weights)
    {
        CheckProbabilities(labels, probabilities);
        if (!UseWeights(ref labels, ref probabilities, ref weights))
        {
            return LogLoss(labels, probabilities);
        }

        var losses = new double[labels.Length];
        for (var i = 0; i < losses.Length; i++)
        {
            losses[i] = Loss(labels[i], probabilities[i]);
            if (double.IsInfinity(losses[i]))
            {
                return double.PositiveInfinity;
            }
        }

        return WeightedMoments.Mean(losses, weights).Mean;
    }

    // double.LogP1 rounds 1 − p first, which loses the digits of a small probability.
    // Subtracting from 0 gives a perfect prediction a loss of 0 and not −0.
    private static double Loss(double label, double probability) =>
        0 - (label == 1 ? Math.Log(probability) : GammaFunctions.LogOnePlus(-probability));

    /// <summary>
    /// Returns the Brier score: the mean squared difference between each probability and the label, 0 or 1.
    /// </summary>
    /// <param name="labels">1 for each positive row and 0 for each negative one.</param>
    /// <param name="probabilities">The probability, from 0 to 1, that each row is positive.</param>
    /// <returns>The score, from 0 for a perfect prediction to 1.</returns>
    /// <exception cref="ArgumentException">There are no rows, the lengths differ, a label is not 0 or 1, or a
    /// probability is not between 0 and 1.</exception>
    public static double BrierScore(ReadOnlySpan<double> labels, ReadOnlySpan<double> probabilities)
    {
        CheckProbabilities(labels, probabilities);
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        for (var i = 0; i < labels.Length; i++)
        {
            var error = probabilities[i] - labels[i];
            sum.Add(error * error);
        }

        return sum.GetSum() / labels.Length;
    }

    /// <summary>
    /// Returns the weighted Brier score: the weighted mean of the squared difference between each probability and the
    /// label, 0 or 1.
    /// </summary>
    /// <param name="labels">1 for each positive row and 0 for each negative one.</param>
    /// <param name="probabilities">The probability, from 0 to 1, that each row is positive.</param>
    /// <param name="weights">One finite weight of 0 or more for each row, with at least one above 0.</param>
    /// <returns>The score, from 0 for a perfect prediction to 1.</returns>
    /// <exception cref="ArgumentException">There are no rows, the lengths differ, a label is not 0 or 1, a probability is
    /// not between 0 and 1, or the weights are not valid.</exception>
    public static double BrierScore(ReadOnlySpan<double> labels, ReadOnlySpan<double> probabilities,
        ReadOnlySpan<double> weights)
    {
        CheckProbabilities(labels, probabilities);
        if (!UseWeights(ref labels, ref probabilities, ref weights))
        {
            return BrierScore(labels, probabilities);
        }

        var errors = new double[labels.Length];
        PinnedPrimitives.Subtract(probabilities, labels, errors);
        PinnedPrimitives.Multiply(errors, errors, errors);
        return WeightedMoments.Mean(errors, weights).Mean;
    }

    /// <summary>
    /// Sorts the rows by score once, for the areas, curves, top rows and groups of one set of scores.
    /// </summary>
    /// <param name="labels">1 for each positive row and 0 for each negative one.</param>
    /// <param name="scores">Finite scores, such as probabilities. Rows that are more likely to be positive have higher
    /// ones.</param>
    /// <exception cref="ArgumentException">There are no rows, the lengths differ, a label is not 0 or 1, or a score is
    /// not finite.</exception>
    public static ScoreRanking Rank(ReadOnlySpan<double> labels, ReadOnlySpan<double> scores)
    {
        CheckScores(labels, scores);
        return new ScoreRanking(labels, scores, hasWeights: false);
    }

    /// <summary>
    /// Sorts the rows by score once, for results in which some rows count for more or less than others.
    /// </summary>
    /// <remarks>The ranking leaves out rows with weight 0. Even when every weight is 1,
    /// <see cref="ScoreRanking.TopShare"/> and <see cref="ScoreRanking.Divide"/> can split a row to reach the
    /// requested weight. Omit the weights to round to whole rows, or use <see cref="ScoreRanking.Top"/> for a fixed
    /// number of rows.</remarks>
    /// <param name="labels">1 for each positive row and 0 for each negative one.</param>
    /// <param name="scores">Finite scores, such as probabilities. Rows that are more likely to be positive have higher
    /// ones.</param>
    /// <param name="weights">One finite weight of 0 or more for each row, with at least one above 0.</param>
    /// <exception cref="ArgumentException">There are no rows, the lengths differ, a label is not 0 or 1, a score is not
    /// finite, or the weights are not valid.</exception>
    public static ScoreRanking Rank(ReadOnlySpan<double> labels, ReadOnlySpan<double> scores,
        ReadOnlySpan<double> weights)
    {
        CheckScores(labels, scores);

        // Unit weights need no separate sums, but a share can still split a row.
        return UseWeights(ref labels, ref scores, ref weights) || weights[0] != 1
            ? new ScoreRanking(labels, scores, weights) : new ScoreRanking(labels, scores, hasWeights: true);
    }

    private static void CheckScores(ReadOnlySpan<double> labels, ReadOnlySpan<double> scores)
    {
        CheckLabels(labels, scores.Length, nameof(scores));
        for (var i = 0; i < scores.Length; i++)
        {
            if (!double.IsFinite(scores[i]))
            {
                throw new ArgumentException($"The score at row {i} must be finite.", nameof(scores));
            }
        }
    }

    internal static void CheckProbabilities(ReadOnlySpan<double> labels, ReadOnlySpan<double> probabilities)
    {
        CheckLabels(labels, probabilities.Length, nameof(probabilities));
        for (var i = 0; i < probabilities.Length; i++)
        {
            CheckProbability(probabilities[i], i, nameof(probabilities));
        }
    }

    internal static void CheckProbability(double value, int row, string parameter)
    {
        if (!(value is >= 0 and <= 1))
        {
            throw new ArgumentException($"The probability at row {row} must be between 0 and 1.", parameter);
        }
    }

    private static void CheckLabels(ReadOnlySpan<double> labels, int predictions, string name)
    {
        if (labels.IsEmpty)
        {
            throw new ArgumentException("At least one row is required.", nameof(labels));
        }

        if (predictions != labels.Length)
        {
            throw new ArgumentException("Supply one value for each label.", name);
        }

        for (var i = 0; i < labels.Length; i++)
        {
            if (labels[i] is not (0 or 1))
            {
                throw new ArgumentException($"The label at row {i} must be 0 or 1.", nameof(labels));
            }
        }
    }
}
