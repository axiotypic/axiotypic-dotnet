// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;

namespace Axiotypic.MachineLearning;

public static partial class Validation
{
    // Single-metric calls use the original delegate and need no per-measure storage.
    private readonly struct Scoring
    {
        internal Scoring(RowMetric metric) => Single = metric;

        internal Scoring(ThresholdSearch search)
            : this((search ?? throw new ArgumentNullException(nameof(search))).Scores, classifier: true) =>
            Search = search;

        internal ThresholdSearch? Search { get; }

        internal Scoring(RegressionMetric metric, BestScore best, ComparedScore compared)
        {
            ArgumentNullException.ThrowIfNull(metric);
            ValidationScore.CheckChoices(best, compared);

            Single = (actual, predicted, _) => metric(actual, predicted);
            Best = best;
            Compared = compared;
        }

        internal Scoring(ValidationScores scores, bool classifier, ClassLabels? classes = null)
        {
            ArgumentNullException.ThrowIfNull(scores);
            if (classes is not null)
            {
                if (scores.All.FirstOrDefault(score => score.Multiclass is null) is { } other)
                {
                    throw new ArgumentException($"The score '{other.Name}' does not support several declared classes. Use "
                        + "ValidationScore.LogLoss or ValidationScore.MulticlassAccuracy.", nameof(scores));
                }
            }
            else if (!classifier && scores.All.Any(score => score.Input != ScoreInput.Values))
            {
                throw new ArgumentException("Probabilities and rankings need a binary classifier.", nameof(scores));
            }
            else if (scores.All.FirstOrDefault(score => score.Input == ScoreInput.ClassProbabilities) is { } several)
            {
                throw new ArgumentException($"The score '{several.Name}' needs a classifier with several declared classes. "
                    + "For two labels use ValidationScore.Accuracy.", nameof(scores));
            }

            Scores = scores;
            Classes = classes;
            FitWeights = scores.FitWeights;
            ScoreWeights = scores.ScoreWeights;
            Best = scores.Primary.Best;
            Compared = scores.Primary.Compared;
        }

        internal BestScore Best { get; }

        internal ComparedScore Compared { get; }

        // The columns of the predictions if there are several classes. Otherwise each row has one prediction.
        internal ClassLabels? Classes { get; }

        internal int Outputs => Classes?.Count ?? 1;

        internal RowMetric? Single { get; }

        internal ValidationScores? Scores { get; }

        internal double[]? FitWeights { get; private init; }

        internal double[]? ScoreWeights { get; private init; }

        internal void CheckRows(int rows)
        {
            if ((FitWeights ?? ScoreWeights) is { } weights)
            {
                RowWeights.CheckLength(weights, rows);
            }
        }

        // A score may change the threshold and the tie rule, but must count the classifier's event.
        internal double[] EncodeTraining(LabelRule rule, double[] targets)
        {
            if (Scores is { } scores)
            {
                CheckDecisionLabels(scores, rule, Search is null ? nameof(scores) : "search");
            }

            return BinaryTargets.EncodeTraining(rule, targets);
        }

        private static void CheckDecisionLabels(ValidationScores scores, LabelRule rule, string parameter)
        {
            foreach (var score in scores.All)
            {
                if (score.DecisionRule is { } decision &&
                    (rule.PositiveLabel != decision.PositiveLabel || rule.NegativeLabel != decision.NegativeLabel))
                {
                    throw new ArgumentException($"The labels for '{score.Name}' must match the classifier's labels.",
                        parameter);
                }
            }
        }

        // Inner splits index the outer training rows locally. Keep one copy if fits and scores share weights.
        internal Scoring ForRows(int[] rows)
        {
            var fit = FitWeights is null ? null : RowWeights.Select(FitWeights, rows);
            var score = ScoreWeights is null ? null
                : ScoreWeights == FitWeights ? fit : RowWeights.Select(ScoreWeights, rows);
            return this with { FitWeights = fit, ScoreWeights = score };
        }

        internal bool KeepModels => Scores?.KeepModels == true;

        // A curve reports each score, even if it is undefined. It never ranks candidates.
        internal bool IsCurve { get; init; }

        // Describe settings only on failure. ForRows keeps the same candidate order and description.
        internal Func<int, string>? DescribeSettings { get; init; }

        internal string DescribePlan(int index)
        {
            var position = index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (DescribeSettings is null)
            {
                return position;
            }

            try
            {
                return $"{position} (settings {DescribeSettings(index)})";
            }
#pragma warning disable CA1031 // A caller's ToString can throw anything. Preserve the original failure.
            catch (Exception)
#pragma warning restore CA1031
            {
                return position;
            }
        }

        // Scores some rows. If the run compares several plans, a failure or a score of NaN names the plan.
        internal double Score(int? planIndex, string place, Func<double> score, CancellationToken cancellationToken)
        {
            if (planIndex is not { } plan)
            {
                return score();
            }

            var value = NameFailure(plan, place, score, cancellationToken);
            return IsCurve ? value : CheckScore(plan, place, value);
        }

        internal double CheckScore(int plan, string place, double score) => !double.IsNaN(score) ? score
            : throw new InvalidOperationException($"The score of the plan at index {DescribePlan(plan)} is not a number {place}.");

        internal T NameFailure<T>(int plan, string place, Func<T> action, CancellationToken cancellationToken)
        {
            try
            {
                return action();
            }
            catch (Exception error) when (error is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                throw new InvalidOperationException($"The plan at index {DescribePlan(plan)} failed {place}: {error.Message}", error);
            }
        }
    }

    // Each fold writes to its own slot. Only the final pooled score sees predictions from different folds.
    internal sealed class ScoreRun(ValidationScores scores, int folds, bool comparing, bool curve = false,
        ClassLabels? classes = null)
    {
        private readonly ScoreValue[][] _heldOut = new ScoreValue[folds][];
        private readonly ScoreValue[][]? _training = curve || scores.IncludeTrainingScores ? new ScoreValue[folds][] : null;
        private ScoreValue[]? _pooled;

        internal FoldTiming[]? Timings { get; } = scores.IncludeTimings ? new FoldTiming[folds] : null;

        internal FoldMeasurements? StartFold(int fold, ValidationProgress? refit, int? search = null) =>
            Timings is null && _training is null && refit is null
                ? null : new FoldMeasurements(this, fold, _training is not null, refit, search ?? fold);

        internal double Measure(double[] targets, double[] predictions, double[]? weights, int? fold, bool training,
            CancellationToken cancellationToken)
        {
            var noWeight = RowWeights.AllZero(weights);
            var observed = classes is null ? null : Array.ConvertAll(targets, position => (int)position);
            ScoreRanking? ranking = null;
            Dictionary<LabelRule, ConfusionMatrix.Counts>? decisions = null;
            var values = new ScoreValue[scores.All.Count];
            for (var i = 0; i < values.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var score = scores.All[i];
                values[i] = noWeight
                    ? new ScoreValue(double.NaN, targets.Length, "Every row being scored has weight 0.")
                    : observed is not null
                    ? new ScoreValue(score.Multiclass!(observed, predictions, classes!.Count, weights), observed.Length, null)
                    : score.Measure(targets, predictions, weights, ref ranking, ref decisions);
                if (i == 0 && comparing && !training && values[i].UndefinedReason is { } reason)
                {
                    throw new InvalidOperationException($"The primary score '{score.Name}' is undefined. {reason}");
                }
            }

            if (fold is { } index)
            {
                var results = training ? _training! : _heldOut;
                results[index] = values;
            }
            else
            {
                _pooled = values;
            }

            return values[0].Value;
        }

        internal MetricScores[] Results()
        {
            var results = new MetricScores[scores.All.Count];
            for (var i = 0; i < results.Length; i++)
            {
                results[i] = new MetricScores(scores.All[i], Array.ConvertAll(_heldOut, row => row[i]), _pooled![i],
                    _training is null ? [] : Array.ConvertAll(_training, row => row[i]));
            }

            return results;
        }
    }

    // Stop both clocks before any optional training predictions or scores. A nested outer fold times its refit only.
    internal sealed class FoldMeasurements(ScoreRun run, int fold, bool includeTraining, ValidationProgress? refit, int search)
    {
        private long _start;
        private long _fitted;

        internal bool IncludeTraining { get; } = includeTraining;

        internal double[]? TrainingPredictions { get; set; }

        internal void StartFit()
        {
            refit?.StartRefit(search);
            if (run.Timings is not null)
            {
                _start = Stopwatch.GetTimestamp();
            }
        }

        internal void StartPrediction()
        {
            refit?.CompleteRefit(search);
            if (run.Timings is not null)
            {
                _fitted = Stopwatch.GetTimestamp();
            }
        }

        internal void EndPrediction()
        {
            if (run.Timings is { } timings)
            {
                var end = Stopwatch.GetTimestamp();
                timings[fold] = new FoldTiming(Stopwatch.GetElapsedTime(_start, _fitted),
                    Stopwatch.GetElapsedTime(_fitted, end));
            }
        }
    }
}
