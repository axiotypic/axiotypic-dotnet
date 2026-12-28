// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

public sealed class RepeatedSelectionTests
{
    private static readonly FitOptions s_options = new() { Seed = 42, MaxDegreeOfParallelism = 3 };
    private static readonly double[] s_y = [1, 4, 2, 1, 3, 5, 2, 3, 6, 1, 3, 7];
    private static readonly double[] s_x = [.. Enumerable.Range(0, 12).Select(i => (double)i)];
    private static Tensor<double> Dense => Column(s_x);
    private static SparseMatrix<double> Sparse => SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(s_x, [12, 1]));
    private static Tensor<double> Column(double[] x) => Tensor.Create(x, [x.Length, 1]);
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EachCandidateMatchesTheSameSeededDrawsAndOnlyTheWinnerIsRefitted(bool holdout)
    {
        RidgeRegressor[] plans = [Regressors.Ridge(0.25), Regressors.Ridge(100)];
        var rule = holdout ? Splits.Holdout(0.25) : Splits.KFold(3);
        var split = Splits.Repeat(rule, 4);
        var progress = new ValidationProgress();
        var scores = new ValidationScores(ValidationScore.RootMeanSquaredError, ValidationScore.MeanAbsoluteError)
        {
            IncludeTrainingScores = true,
            KeepModels = true,
            IncludeTimings = true,
            Progress = progress,
        }.WithWeights(s_y);
        var result = Validation.SelectBestRepeated(plans, Dense, s_y, split, scores, s_options, Token);
        var serial = s_options with { MaxDegreeOfParallelism = 1 };
        var check = new ValidationScores(scores.Primary, scores.All[1]) { IncludeTrainingScores = true }.WithWeights(s_y);
        var reports = plans.Select(plan =>
            Validation.CrossValidateRepeated(plan, Dense, s_y, split, check, serial, Token)).ToArray();
        Assert.Equal(42UL, result.Best.Seed);
        Assert.Equal(reports[0].MeanPooledScore <= reports[1].MeanPooledScore ? 0 : 1, result.BestIndex);
        Assert.Equal(reports[result.BestIndex].Predictions, result.Best.Predictions);
        Assert.Equal(reports[result.BestIndex].TestCounts, result.Best.TestCounts);
        var final = plans[result.BestIndex].FitWeighted(Dense, s_y, s_y, s_options, Token);
        Assert.Equal(final.Predict(Dense), result.Model.Predict(Dense));
        for (var i = 0; i < plans.Length; i++)
        {
            Assert.Equal(reports[i].MeanPooledScore, result.Scores[i].ComparedValue);
            for (var r = 0; r < split.Repetitions; r++)
            {
                var expected = reports[i].Repetitions[r];
                var actual = result.Scores[i].Repetitions[r];
                Assert.Equal(expected.PooledScore, actual.PooledScore);
                Assert.Equal(expected.MeanFoldScore, actual.MeanFoldScore);
                Assert.Equal(expected.Metrics[0].FoldScores.Select(s => s.Value), actual.FoldScores);
                Assert.Equal(expected.Metrics[1].TrainingScores.Select(s => s.Value),
                    actual.Metrics[1].TrainingScores.Select(s => s.Value));
                Assert.Equal(rule.Folds, actual.Timings.Count);
                Assert.Equal(rule.Folds, result.Best.Repetitions[r].FoldModels.Count);
            }
        }

        var state = progress.Read();
        Assert.Equal(2 * 4 * rule.Folds, state.FoldCount);
        Assert.Equal(state.FoldCount, state.CompletedFolds);
        var search = Assert.Single(state.Searches);
        Assert.Equal(1, search.CandidateIndex);
        Assert.Equal(4 * rule.Folds, search.CompletedFolds);
        Assert.True(search.RefitCompleted);
    }

    [Theory]
    [InlineData(ComparedScore.Pooled, 0)]
    [InlineData(ComparedScore.MeanOfFolds, 1)]
    public void ThePrimaryComparisonRuleDecidesHowToCountRepeatedRows(ComparedScore compared, int winner)
    {
        // Three zeros in one split, the same ten in two others. Pooling counts that ten once.
        double[] y = [0, 0, 0, 10, 5];
        var rows = Splits.FromRows([new(5, [4], [0, 1, 2]), new(5, [4], [3]), new(5, [4], [3])], 2);
        var score = new ValidationScore("negative error", (a, b) => -Metrics.MeanAbsoluteError(a, b),
            BestScore.Largest, compared);
        var scores = new ValidationScores(score, ValidationScore.RSquared);
        Constant[] plans = [new(0), new(10), new(10)];
        var selection = Validation.SelectBestRepeated(plans, Column(y), y, rows, scores, s_options, Token);
        Assert.Equal(winner, selection.BestIndex);
        Assert.Equal(-2.5, selection.Scores[0].MeanPooledScore);
        Assert.Equal(-10.0 / 3, selection.Scores[1].MeanFoldScore, 12);
        Assert.Equal([2, 2, 2, 4, 0], selection.Best.TestCounts);
        Assert.Equal(10, selection.Best.Predictions.Count);
        Assert.Equal(10 * winner, selection.Model.Mean);
        Assert.NotNull(selection.Scores[0].Repetitions[0].Metrics[1].FoldScores[1].UndefinedReason);
        Assert.All(selection.Best.Repetitions, repetition => Assert.Empty(repetition.FoldModels));
        for (var i = 0; i < plans.Length; i++)
        {
            Assert.Equal(i == winner ? 7 : 6, plans[i].Fits);
        }
    }

    [Fact]
    public void InnerSplitsRemapUnsortedRowsAndWeightsAndExcludeEveryOtherRow()
    {
        int[] training = [6, 1, 4, 2];
        var outer = Splits.FromRows([new RowSplit(9, training, [7, 5])], 2);
        var inner = Splits.FromRows([new RowSplit(4, [2, 0], [1, 3]), new RowSplit(4, [1, 3], [0])], 2);
        double[] weights = [1000, 3, 1, 600, 1, 1, 2, 2, 800];
        var y = s_x[..9];
        var monitor = new ValidationProgress();
        var request = new ValidationScores(ValidationScore.MeanAbsoluteError)
        {
            KeepModels = true,
            IncludeTrainingScores = true,
            IncludeTimings = true,
            Progress = monitor,
        }.WithWeights(weights);
        var fits = new ConcurrentBag<(ulong Seed, int[] Rows)>();
        Recorder[] candidates = [new(fits), new(fits)];
        var calls = 0;
        var result = Validation.EvaluateSelectionRepeated(candidates, Column(y), y, outer, rows =>
        {
            Interlocked.Increment(ref calls);
            Assert.Equal(training, rows);
            Assert.Throws<NotSupportedException>(() => ((IList<int>)rows)[0] = 8);
            return inner;
        }, request, s_options, Token);
        Assert.Equal(2, calls);
        Assert.Equal(18, fits.Count);
        Assert.Equal(2, result.Selections.Count);
        Assert.Equal([7, 5, 7, 5], result.Outer.Predictions.Select(p => p.Row));
        Assert.All(result.Outer.Predictions, p => Assert.Equal(3, p.Value, 12));
        Assert.Equal(10.0 / 3, result.Outer.MeanPooledScore, 12);
        for (var r = 0; r < 2; r++)
        {
            var choice = result.Selections[r];
            Assert.Equal(r, choice.Repetition);
            Assert.Equal(0, choice.Split);
            Assert.Equal(0, choice.BestIndex);
            var seed = PhiloxStreams.Create(outer.SeedFor(42, r), RandomStreamOperation.LearningSplit, 1, 0).NextUInt64();
            Assert.Equal(seed, choice.Seed);
            Assert.Single(fits, f => f.Seed == seed && f.Rows.SequenceEqual(training));
            var run = result.Outer.Repetitions[r];
            Assert.Equal(3, Assert.Single(run.FoldModels).Mean, 12);
            Assert.Single(run.Timings);
            for (var j = 0; j < 2; j++)
            {
                var draws = fits.Where(f => f.Seed == inner.SeedFor(seed, j)).ToArray();
                Assert.Equal(2, draws.Count(f => f.Rows.SequenceEqual([4, 6])));
                Assert.Equal(2, draws.Count(f => f.Rows.SequenceEqual([1, 2])));
                var report = choice.Scores[1].Repetitions[j];
                Assert.Equal(16.0 / 3 - 1.25, report.FoldScores[0], 12);
                Assert.Equal(6 - 1.25, report.FoldScores[1], 12);
                Assert.Equal(2, report.Metrics[0].TrainingScores.Count);
                Assert.Equal(2, report.Timings.Count);
            }
        }

        var state = monitor.Read();
        Assert.Equal(2, state.FoldCount);
        Assert.Equal(2, state.CompletedFolds);
        Assert.Equal(2, state.Searches.Count);
        Assert.All(state.Searches, search =>
        {
            Assert.Equal(4, search.CompletedFolds);
            Assert.True(search.RefitStarted && search.RefitCompleted);
        });
    }

    [Fact]
    public void EachOuterDrawMatchesOrdinaryNestedSelectionWithASeparateInnerSeed()
    {
        RidgeRegressor[] plans = [Regressors.Ridge(1), Regressors.Ridge(50)];
        var outer = Splits.KFold(3);
        var repeated = Splits.Repeat(outer, 3);
        var inner = Splits.Holdout(0.25);
        var request = new ValidationScores(ValidationScore.RootMeanSquaredError) { KeepModels = true };
        var result = Validation.EvaluateSelectionRepeated(plans, Dense, s_y, repeated, _ => Splits.Repeat(inner, 1),
            request, s_options, Token);
        Assert.Equal(9, result.Selections.Count);
        Assert.All(result.Outer.TestCounts, n => Assert.Equal(3, n));
        for (var r = 0; r < repeated.Repetitions; r++)
        {
            var options = new FitOptions { Seed = repeated.SeedFor(42, r) };
            var expected = Validation.EvaluateSelection(request, plans, Dense, s_y, outer, _ => inner, options, Token);
            var actual = result.Outer.Repetitions[r];
            Assert.Equal(expected.Outer.PooledScore, actual.PooledScore);
            for (var i = 0; i < outer.Folds; i++)
            {
                var winner = expected.Selections[i];
                var choice = result.Selections[r * outer.Folds + i];
                Assert.Equal((r, i), (choice.Repetition, choice.Split));
                Assert.Equal(winner.Seed, choice.Seed);
                Assert.Equal(winner.BestIndex, choice.BestIndex);
                Assert.Equal(winner.Scores.Select(s => s.PooledScore), choice.Scores.Select(s => s.MeanPooledScore));
                Assert.Equal(expected.Outer.FoldModels[i].Predict(Dense), actual.FoldModels[i].Predict(Dense));
            }

            foreach (var prediction in result.Outer.Predictions.Where(p => p.Repetition == r))
            {
                Assert.Equal(expected.Outer.Predictions[prediction.Row], prediction.Value);
            }
        }
    }

    [Fact]
    public void BothClassifierRepresentationsKeepGroupsClassesAndWeightsWithinEachSearch()
    {
        int[] groups = [0, 1, 2, 3, 4, 5, 0, 1, 2, 3, 4, 5];
        double[] y = [7, 7, 7, 7, 7, 7, -2, -2, -2, -2, -2, -2];
        var plan = Classifiers.PositiveShare(new LabelRule(7, -2));
        PositiveShareClassifier[] plans = [plan, plan];
        var outer = Splits.Repeat(Splits.StratifiedGroupKFold(3, groups, y), 2);
        var inner = Splits.StratifiedGroupKFold(2, groups, y);
        SplitSequence Local(IReadOnlyList<int> rows) => Splits.Repeat(inner.ForRows(rows), 2);
        var scores = new ValidationScores(ValidationScore.LogLoss, ValidationScore.AreaUnderRocCurve).WithWeights(s_y);
        var serial = s_options with { MaxDegreeOfParallelism = 1 };
        var dense = Validation.EvaluateSelectionRepeated(plans, Dense, y, outer, Local, scores, serial, Token);
        var sparse = Validation.EvaluateSelectionRepeated(plans, Sparse, y, outer, Local, scores, s_options, Token);
        Assert.Equal(dense.Outer.Predictions, sparse.Outer.Predictions);
        Assert.Equal(dense.Outer.MeanPooledScore, sparse.Outer.MeanPooledScore);
        var selected = Validation.SelectBestRepeated(plans, Dense, y, outer, scores, serial, Token);
        var other = Validation.SelectBestRepeated(plans, Sparse, y, outer, scores, s_options, Token);
        Assert.Equal(selected.Best.Predictions, other.Best.Predictions);
        Assert.Equal(s_y.Take(6).Sum() / s_y.Sum(), other.Model.PositiveShare, 12);
        foreach (var choice in sparse.Selections)
        {
            var rows = sparse.Outer.Repetitions[choice.Repetition].Splits[choice.Split].TrainingRows;
            var local = Local(rows);
            var labels = rows.Select(row => y[row]).ToArray();
            var weights = rows.Select(row => s_y[row]).ToArray();
            var metrics = new ValidationScores(ValidationScore.LogLoss, ValidationScore.AreaUnderRocCurve)
                .WithWeights(weights);
            var report = Validation.CrossValidateRepeated(plan, Column(labels), labels, local,
                metrics, new FitOptions { Seed = choice.Seed }, Token);
            Assert.Equal(0, choice.BestIndex);
            Assert.Equal(report.MeanPooledScore, choice.Scores[1].ComparedValue);
            Assert.Equal(report.Repetitions[1].Metrics[1].PooledScore.Value,
                choice.Scores[0].Repetitions[1].Metrics[1].PooledScore.Value);
        }
    }

    [Fact]
    public void SparseAndTextSearchesFitOnlyTheirTrainingRowsAndRefitAllRowsForDeployment()
    {
        var outer = Splits.FromRows([new RowSplit(12, [2, 0, 3, 5, 1, 7], [8, 9])], 2);
        var inner = Splits.Repeat(Splits.KFold(2), 2);
        var scores = new ValidationScores(ValidationScore.MeanAbsoluteError) { KeepModels = true }
            .WithWeights(s_y, WeightUse.ScoreOnly);
        SparseRidgeRegressor[] numeric = [Regressors.SparseRidge(1), Regressors.SparseRidge(10)];
        var selected = Validation.SelectBestRepeated(numeric, Sparse, s_y, outer, scores, s_options, Token);
        Assert.Equal(numeric[selected.BestIndex].Fit(Sparse, s_y, s_options, Token).Predict(Sparse),
            selected.Model.Predict(Sparse));
        var nested = Validation.EvaluateSelectionRepeated(numeric, Sparse, s_y, outer, _ => inner, scores, s_options, Token);
        Assert.Equal(4, nested.Outer.Predictions.Count);

        string[] documents = ["red", "blue", "red", "red blue", "green", "red", "green", "blue",
            "yellow", "yellow", "green", "green"];
        var plans = numeric.Select(plan => TextPipeline.Start(Transforms.CountWords()).Then(plan)).ToArray();
        var selection = Validation.SelectBestRepeated(plans, documents, s_y, outer, scores, s_options, Token);
        Assert.Contains("yellow", selection.Model.WordCounter.Words);
        Assert.Contains("green", selection.Model.WordCounter.Words);
        var result = Validation.EvaluateSelectionRepeated(plans, documents, s_y, outer, _ => inner, scores, s_options, Token);
        foreach (var run in result.Outer.Repetitions)
        {
            Assert.Equal(["blue", "red"], Assert.Single(run.FoldModels).WordCounter.Words);
        }

        Assert.Throws<NotSupportedException>(() => Validation.SelectBestRepeated(plans, documents, s_y, outer,
            scores.WithWeights(s_y), s_options, Token));
    }

    [Fact]
    public void SearchFailuresNameThePlanAndBothSplitsAndPreserveCancellation()
    {
        var outer = Splits.FromRows([new RowSplit(12, [3, 1, 4, 8], [2])], 2);
        var inner = Splits.FromRows([new RowSplit(4, [2, 0], [3])], 2);
        MeanRegressor[] plans = [Regressors.Mean()];
        var calls = 0;
        var score = new ValidationScore("sometimes undefined", (_, _) =>
            Interlocked.Increment(ref calls) == 3 ? double.NaN : 0, BestScore.Smallest);
        var progress = new ValidationProgress();
        var request = new ValidationScores(score) { Progress = progress };
        var error = Assert.Throws<InvalidOperationException>(() => Validation.EvaluateSelectionRepeated(plans, Dense,
            s_y, outer, _ => inner, request, s_options, Token));
        Assert.Contains("outer repetition 0, split 0", error.Message, StringComparison.Ordinal);
        Assert.Contains("plan at index 0", error.Message, StringComparison.Ordinal);
        Assert.Contains("on repetition 1, split 0", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, progress.Read().CompletedFolds);
        Assert.Equal(1, progress.Read().Searches[0].CompletedFolds);
        Assert.False(progress.Read().Searches[0].RefitStarted);

        using var source = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() => Validation.EvaluateSelectionRepeated(plans, Dense,
            s_y, outer, _ =>
            {
                source.Cancel();
                return inner;
            }, options: s_options, cancellationToken: source.Token));
        Assert.Throws<ArgumentException>("plans", () => Validation.SelectBestRepeated(Array.Empty<MeanRegressor>(),
            Dense, s_y, outer, cancellationToken: Token));
        Assert.Throws<ArgumentException>("plans", () => Validation.SelectBestRepeated(
            new[] { Classifiers.PositiveShare(), Classifiers.PositiveShare(new LabelRule(7, -2)) },
            Dense, s_y, outer, cancellationToken: Token));
    }

    [Fact]
    public void EveryOuterSplitTracksItsOwnSearchAndRefitEvenWithDifferentInnerLengths()
    {
        var outer = Splits.FromRows([new(12, [1, 2, 0], [4]), new(12, [2, 0, 1, 3], [4, 5])], 2);
        var progress = new ValidationProgress();
        var scores = new ValidationScores(ValidationScore.MeanAbsoluteError) { Progress = progress };
        MeanRegressor[] plans = [Regressors.Mean()];
        var report = Validation.EvaluateSelectionRepeated(plans, Dense, s_y, outer,
            rows => Splits.Repeat(Splits.KFold(2), rows.Count - 2), scores, s_options, Token);
        var snapshot = progress.Read();
        Assert.Equal(4, snapshot.CompletedFolds);
        Assert.Equal([2, 4, 2, 4], snapshot.Searches.Select(s => s.CompletedFolds));
        Assert.All(snapshot.Searches, s => Assert.True(s.RefitCompleted));
        Assert.Equal([1, 2, 1, 2], report.Selections.Select(s => s.Scores[0].Repetitions.Count));
        Assert.Equal(4, report.Outer.TestCounts[4]);
        Assert.Equal(2, report.Outer.TestCounts[5]);
        Assert.Equal(2, report.Outer.Repetitions[1].Metrics[0].PooledScore.SampleCount);
    }

    [Fact]
    public void AnOuterScoringFailureIdentifiesTheChoiceAndAnUndefinedOuterScoreIsReported()
    {
        var outer = Splits.FromRows([new(12, [0, 1, 2, 3], [4])], 2);
        var inner = Splits.Repeat(Splits.KFold(2), 1);
        MeanRegressor[] plans = [Regressors.Mean()];
        var failing = new ValidationScore("pairs only", (a, _) => a.Length == 1
            ? throw new ArgumentException("Expected a pair.") : 0, BestScore.Smallest);
        var error = Assert.Throws<InvalidOperationException>(() => Validation.EvaluateSelectionRepeated(plans, Dense, s_y,
            outer, _ => inner, new ValidationScores(failing), s_options, Token));
        Assert.Contains("outer repetition 0, split 0 for the plan at index 0", error.Message, StringComparison.Ordinal);
        Assert.IsType<ArgumentException>(error.InnerException);
        var scores = new ValidationScores(ValidationScore.MeanAbsoluteError)
            .WithWeights([1, 1, 1, 1, 0, 1, 1, 1, 1, 1, 1, 1], WeightUse.ScoreOnly);
        var report = Validation.EvaluateSelectionRepeated(plans, Dense, s_y, outer, _ => inner, scores, s_options, Token);
        Assert.True(double.IsNaN(report.Outer.MeanPooledScore));
        Assert.Throws<InvalidOperationException>(() =>
            Validation.SelectBestRepeated(plans, Dense, s_y, outer, scores, s_options, Token));
    }

    [Fact]
    public void InnerCandidatesDoNotAllocateTheReturnedPredictionHistory()
    {
        const int Rows = 2048;
        const int Draws = 4;
        var y = new double[Rows + 1];
        var x = Column(y);
        var inner = Splits.Repeat(Splits.KFold(2), Draws);
        var outer = Splits.FromRows([new RowSplit(Rows + 1, [.. Enumerable.Range(0, Rows)], [Rows])]);
        var settings = new FitOptions { Seed = 42 };
        MeanRegressor[] plans = [Regressors.Mean(), Regressors.Mean()];
        var nested = AllocationCounter.Allocated(() => Validation.EvaluateSelectionRepeated(plans, x, y, outer,
            _ => inner, options: settings, cancellationToken: Token));
        var targets = y[..Rows];
        var features = Column(targets);
        var standalone = AllocationCounter.Allocated(() => Validation.SelectBestRepeated(plans, features, targets,
            inner, options: settings, cancellationToken: Token));

        // Both searches fit and score the same number of rows. Only the standalone call needs a history.
        // Allow for the outer refit and the inner mapping from local to source indices.
        Assert.True(standalone - nested >= (long)Rows * Draws * sizeof(double),
            $"Standalone allocated {standalone} bytes and nested allocated {nested}.");
    }

    private sealed class Constant(double value) : IRegressor<MeanRegressionModel>
    {
        private int _fits;
        internal int Fits => _fits;

        public MeanRegressionModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _fits);
            return new MeanRegressionModel(1, value);
        }
    }

    private sealed class Recorder(ConcurrentBag<(ulong Seed, int[] Rows)> fits, int[]? bound = null)
        : IWeightedRegressor<MeanRegressionModel>, IRowSubsetRegressor<MeanRegressionModel>
    {
        public IRegressor<MeanRegressionModel> ForRows(int sourceCount, int[] rows)
        {
            Assert.Equal(9, sourceCount);
            return new Recorder(fits, rows);
        }

        public MeanRegressionModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
            CancellationToken cancellationToken = default) => throw new InvalidOperationException("Missing fit weights.");

        public MeanRegressionModel FitWeighted(Tensor<double> features, double[] targets, double[] weights,
            FitOptions? options = null, CancellationToken cancellationToken = default)
        {
            Assert.NotNull(bound);
            Assert.Equal(1, options!.MaxDegreeOfParallelism);
            Assert.Equal(bound.Select(row => (double)row), targets);
            for (var i = 0; i < bound.Length; i++)
            {
                Assert.Equal(targets[i], features[i, 0]);
            }

            fits.Add((options.Seed!.Value, bound));
            return Regressors.Mean().FitWeighted(features, targets, weights, options, cancellationToken);
        }
    }
}
