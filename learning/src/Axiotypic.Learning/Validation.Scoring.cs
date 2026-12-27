// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;

namespace Axiotypic.Learning;

public static partial class Validation
{
    // Single-metric calls use the original delegate and need no per-measure storage.
    private readonly struct Scoring
    {
        internal Scoring(RowMetric metric) => Single = metric;

        internal Scoring(RegressionMetric metric, BestScore best, ComparedScore compared)
        {
            ArgumentNullException.ThrowIfNull(metric);
            if (!Enum.IsDefined(best))
            {
                throw new ArgumentOutOfRangeException(nameof(best), best, "The choice of the best score is unknown.");
            }

            if (!Enum.IsDefined(compared))
            {
                throw new ArgumentOutOfRangeException(nameof(compared), compared, "The choice of the score to compare is unknown.");
            }

            Single = (actual, predicted, _) => metric(actual, predicted);
            Best = best;
            Compared = compared;
        }

        internal Scoring(ValidationScores scores, bool classifier)
        {
            ArgumentNullException.ThrowIfNull(scores);
            if (!classifier && scores.All.Any(score => score.Input != ScoreInput.Values))
            {
                throw new ArgumentException("Probabilities and rankings need a binary classifier.", nameof(scores));
            }

            Scores = scores;
            Best = scores.Primary.Best;
            Compared = scores.Primary.Compared;
        }

        internal BestScore Best { get; }

        internal ComparedScore Compared { get; }

        internal RowMetric? Single { get; }

        internal ValidationScores? Scores { get; }

        internal bool KeepModels => Scores?.KeepModels == true;
    }

    // Each fold writes to its own slot. Only the final pooled score sees predictions from different folds.
    private sealed class ScoreRun(ValidationScores scores, int folds, bool comparing)
    {
        private readonly ScoreValue[][] _heldOut = new ScoreValue[folds][];
        private readonly ScoreValue[][]? _training = scores.IncludeTrainingScores ? new ScoreValue[folds][] : null;
        private ScoreValue[]? _pooled;

        internal FoldTiming[]? Timings { get; } = scores.IncludeTimings ? new FoldTiming[folds] : null;

        internal FoldMeasurements? StartFold(int fold) =>
            Timings is null && _training is null ? null : new FoldMeasurements(this, fold, _training is not null);

        internal double Measure(double[] targets, double[] predictions, int? fold, bool training,
            CancellationToken cancellationToken)
        {
            ScoreRanking? ranking = null;
            var values = new ScoreValue[scores.All.Count];
            for (var i = 0; i < values.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var score = scores.All[i];
                values[i] = score.Measure(targets, predictions, ref ranking);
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
    private sealed class FoldMeasurements(ScoreRun run, int fold, bool includeTraining)
    {
        private long _start;
        private long _fitted;

        internal bool IncludeTraining { get; } = includeTraining;

        internal double[]? TrainingPredictions { get; set; }

        internal void StartFit()
        {
            if (run.Timings is not null)
            {
                _start = Stopwatch.GetTimestamp();
            }
        }

        internal void StartPrediction()
        {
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
