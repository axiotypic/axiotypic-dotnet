// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Chooses a cutoff by scoring the decisions on pooled held-out probabilities.</summary>
/// <remarks>
/// Use with <c>Validation.SelectThreshold</c> or <c>Validation.EvaluateThreshold</c>. The objective supplies the
/// labels and the tie rule. Its fixed threshold is replaced. The search starts at 1 with ties negative and ends
/// at 0 with ties positive. In between it tests every distinct probability of positive weight in descending order.
/// A rule already tested at an endpoint is counted once. The first best defined score wins.
/// </remarks>
/// <example>
/// A cutoff of 0.6 includes both positive rows and neither negative row. The next lower cutoff would add a false alarm.
/// Evaluate the selected rule on separate data.
/// <code>
/// using Axiotypic.MachineLearning;
///
/// var search = new ThresholdSearch(ValidationScore.F1(new LabelRule()));
/// var curve = search.Find([0, 1, 0, 1], [0.1, 0.6, 0.4, 0.9]);
/// double cutoff = curve.LabelRule.Threshold; // 0.6
/// </code>
/// The F# call uses the same default rule, which includes the row at the cutoff. F1 divides twice the number
/// of true positives by that amount plus the false alarms and misses. Here F1 is 4 / (4 + 0 + 0) = 1.
/// <code language="fsharp">
/// open Axiotypic.MachineLearning
///
/// let search = ThresholdSearch(ValidationScore.F1(LabelRule()))
/// let labels = [| 0.; 1.; 0.; 1. |]
/// let probabilities = [| 0.1; 0.6; 0.4; 0.9 |]
/// let curve = search.Find(labels, probabilities)
/// let cutoff = curve.LabelRule.Threshold // 0.6
/// let score = curve.BestScore // 1
/// </code>
/// </example>
public sealed class ThresholdSearch
{
    /// <summary>Uses the same decision score to choose both the cutoff and the plan.</summary>
    /// <param name="objective">Decision score to optimize. It supplies the labels, tie rule and direction of
    /// comparison.</param>
    /// <exception cref="ArgumentException">The objective does not score binary decisions.</exception>
    public ThresholdSearch(ValidationScore objective)
    {
        ArgumentNullException.ThrowIfNull(objective);
        if (objective.DecisionRule is null)
        {
            throw new ArgumentException("Supply a decision score such as total cost or balanced accuracy.", nameof(objective));
        }

        Scores = new ValidationScores(objective);
    }

    private ThresholdSearch(ValidationScores scores) => Scores = scores;

    internal ValidationScores Scores { get; }

    /// <summary>Gets the score and its direction of preference.</summary>
    public ValidationScore Objective => Scores.Primary;

    /// <summary>Copies the weights for the fits, the scores or both. This search stays unchanged.</summary>
    /// <param name="weights">One finite, nonnegative weight per row, with at least one positive weight.</param>
    /// <param name="weightUse">Whether to weight fitting, scoring or both.</param>
    public ThresholdSearch WithWeights(double[] weights, WeightUse weightUse = WeightUse.FitAndScore) =>
        new(Scores.WithWeights(weights, weightUse));

    /// <summary>Chooses a threshold from existing held-out probabilities and the original labels.</summary>
    /// <remarks>Only scoring weights affect this call. Use separate rows to test the chosen rule.</remarks>
    /// <param name="labels">Observed labels in the original coding of the objective.</param>
    /// <param name="probabilities">Probability of the positive label for each observation, in [0, 1].</param>
    /// <returns>The scores at the tested cutoffs and the best rule for these rows.</returns>
    /// <exception cref="ArgumentException">The rows, labels, probabilities or weights are invalid.</exception>
    /// <exception cref="InvalidOperationException">The objective is undefined at every cutoff.</exception>
    public ThresholdCurve Find(ReadOnlySpan<double> labels, ReadOnlySpan<double> probabilities) =>
        Sweep(Objective.DecisionRule!.EncodeTargets(labels, nameof(labels)), probabilities, Scores.ScoreWeights,
            CancellationToken.None);

    internal ThresholdCurve Sweep(ReadOnlySpan<double> encoded, ReadOnlySpan<double> probabilities,
        ReadOnlySpan<double> weights, CancellationToken cancellationToken)
    {
        Metrics.CheckProbabilities(encoded, probabilities);
        if (!weights.IsEmpty)
        {
            RowWeights.Check(weights, encoded.Length);
        }

        var labels = Objective.DecisionRule!;
        var rows = RowWeights.FindPositive(weights) ?? Enumerable.Range(0, encoded.Length).ToArray();
        var sorted = RowWeights.Select(probabilities, rows);
        Array.Sort(sorted, rows);

        var hits = new ConfusionMatrix.Cell();
        var alarms = new ConfusionMatrix.Cell();
        var correctNegatives = new ConfusionMatrix.Cell();
        var misses = new ConfusionMatrix.Cell();
        foreach (var row in rows)
        {
            (encoded[row] == 1 ? ref misses : ref correctNegatives).Add(weights.IsEmpty ? 1 : weights[row]);
        }

        var points = new List<ThresholdPoint>();
        var best = -1;
        Record(1, false);
        var i = rows.Length;
        while (i > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Adding 0 turns -0 into 0, so the order of equal rows cannot change the sign.
            var threshold = sorted[i - 1] + 0.0;
            if (!labels.TieIsPositive && threshold != 1)
            {
                Record(threshold, false);
            }

            // Move the entire group before scoring an inclusive cutoff. Subtract each weight
            // from the unrounded cell so a large weight cannot hide the rows still below the cutoff.
            do
            {
                var row = rows[--i];
                var weight = weights.IsEmpty ? 1 : weights[row];
                if (encoded[row] == 1)
                {
                    misses.Remove(weight);
                    hits.Add(weight);
                }
                else
                {
                    correctNegatives.Remove(weight);
                    alarms.Add(weight);
                }
            }
            while (i > 0 && sorted[i - 1] == threshold);

            if (labels.TieIsPositive)
            {
                Record(threshold, true);
            }
        }

        if (!labels.TieIsPositive || sorted[0] != 0)
        {
            Record(0, true);
        }

        return best >= 0 ? new ThresholdCurve(points, best, labels)
            : throw new InvalidOperationException($"The score '{Objective.Name}' is undefined at every threshold.");

        void Record(double threshold, bool tieIsPositive)
        {
            var value = Objective.ScoreDecisions(new ConfusionMatrix.Counts(hits, alarms, correctNegatives, misses));
            if (!double.IsNaN(value) && (best < 0 || (Objective.Best == BestScore.Smallest
                ? value < points[best].Score : value > points[best].Score)))
            {
                best = points.Count;
            }

            points.Add(new ThresholdPoint(threshold, tieIsPositive, value));
        }
    }
}
