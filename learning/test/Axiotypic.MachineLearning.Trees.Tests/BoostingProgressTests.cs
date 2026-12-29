// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using static Axiotypic.MachineLearning.SavedFiles;
using static Axiotypic.MachineLearning.Trees.BoostedTreesTests;

namespace Axiotypic.MachineLearning.Trees;

public sealed class BoostingProgressTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static FitOptions Options(int workers) => new() { Seed = 848, MaxDegreeOfParallelism = workers };

    private static BoostedTreesRegressor Plan => TreeRegressors.BoostedTrees(8, 0.5,
        tree: TreeRegressors.RegressionTree(maxLeaves: 2));

    [Fact]
    public void TheFirstTreeWinsButTheFitCompletesThree()
    {
        var progress = new BoostingProgress();
        Assert.Equal(BoostingPhase.Waiting, progress.Read().Phase);
        var previous = new List<BoostingSnapshot>();
        var plan = Plan.StopEarly(Splits.FromAssignments([0, -1, -1, 0]), patience: 2,
            metrics: [Metrics.RootMeanSquaredError, ReadDuringScoring]);
        // Training on 0 and 10 starts at 5. Half the correction predicts both held-out targets exactly.
        var model = plan.FitWithProgress(Column(1, 2, 3, 4), [2.5, 0, 10, 7.5], progress,
            options: Options(1), cancellationToken: Token);
        Assert.Equal(1, model.TreeCount);
        Assert.Equal([2.5, 0, 1.25, 1.875], model.EarlyStopping!.Scores[0]);
        Assert.Equal(4, previous.Count);
        Assert.Equal(BoostingPhase.Preparing, previous[0].Phase);
        Assert.Null(previous[0].Score);
        Assert.Null(previous[0].BestTreeCount);
        Assert.Equal(BoostingPhase.InitialPrediction, previous[1].Phase);
        Assert.Equal(0, previous[1].CompletedTrees);
        Assert.Equal(2.5, previous[1].Score);
        Assert.Equal(0, previous[1].BestTreeCount);
        Assert.Equal(1, previous[2].CompletedTrees);
        Assert.Equal(2, previous[3].CompletedTrees);

        var last = progress.Read();
        Assert.Equal(BoostingPhase.TreeCompleted, last.Phase);
        Assert.Equal(8, last.TreeLimit);
        Assert.Equal(3, last.CompletedTrees);
        Assert.Equal(1.875, last.Score);
        Assert.Equal(1, last.BestTreeCount);
        Assert.Equal(0, last.BestScore);

        double ReadDuringScoring(ReadOnlySpan<double> actual, ReadOnlySpan<double> predictions, ReadOnlySpan<double> weights)
        {
            previous.Add(progress.Read());
            return Metrics.MeanAbsoluteError(actual, predictions, weights);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void FixedRoundsKeepEveryTreeAndHaveNoHeldOutScore(int workers)
    {
        var (x, y) = MakeData(8192, 9);
        var options = Options(workers);
        var plan = TreeRegressors.BoostedTrees(6, 0.2, rowShare: 0.8, columnShare: 0.8);
        var expected = plan.Fit(x, y, options, Token);
        var progress = new BoostingProgress();
        var actual = plan.FitWithProgress(x, y, progress, options: options, cancellationToken: Token);
        AssertSameModel(expected, actual);
        AssertSameBits(expected.Predict(x), actual.Predict(x));
        var last = progress.Read();
        Assert.Equal(BoostingPhase.TreeCompleted, last.Phase);
        Assert.Equal(6, last.CompletedTrees);
        Assert.Equal(actual.TreeCount, last.CompletedTrees);
        Assert.Null(last.Score);
        Assert.Null(last.BestScore);
        Assert.Null(last.BestTreeCount);
    }

    [Theory]
    [InlineData(1024, 4)] // Both preparation loops choose the serial path for this small input.
    [InlineData(8192, 1)] // Several encoding chunks run on one worker.
    public void PreCanceledEarlyStoppingLeavesInputsAndMonitorReadyForRetry(int rows, int workers)
    {
        var (x, y) = MakeData(rows, 12);
        var plan = Plan.StopEarly(Splits.Holdout(0.2), patience: 3, metrics: [Metrics.MeanAbsoluteError]);
        var expected = plan.Fit(x, y, Options(1), Token);
        var progress = new BoostingProgress();
        var canceled = new CancellationToken(canceled: true);
        var error = Assert.Throws<OperationCanceledException>(() =>
            plan.FitWithProgress(x, y, progress, options: Options(workers), cancellationToken: canceled));
        Assert.Equal(canceled, error.CancellationToken);
        Assert.Equal(BoostingPhase.Waiting, progress.Read().Phase);

        var actual = plan.FitWithProgress(x, y, progress, options: Options(workers), cancellationToken: Token);
        AssertSameModel(expected, actual);
        AssertSameBits(expected.Predict(x), actual.Predict(x));
        Assert.Equal(expected.EarlyStopping!.HeldOutRows, actual.EarlyStopping!.HeldOutRows);
        var scores = expected.EarlyStopping.Scores.Single();
        AssertSameBits(scores.ToArray(), actual.EarlyStopping.Scores.Single().ToArray());
        Assert.Equal(scores.Count - 1, progress.Read().CompletedTrees);
        Assert.Equal(expected.TreeCount, progress.Read().BestTreeCount);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public async Task SkippingRoundsPreservesTheWeightedModelAndEveryScore(int workers)
    {
        var token = Token;
        var (x, y) = MakeData(8192, 12);
        var weights = Enumerable.Range(0, y.Length).Select(i => (double)(i % 7)).ToArray();
        var options = Options(workers);
        var boosting = TreeRegressors.BoostedTrees(8, 0.2, RegressionLoss.Huber(0.5),
            TreeRegressors.RegressionTree(maxLeaves: 8), rowShare: 0.8, columnShare: 0.8);
        var plan = boosting.StopEarly(Splits.Holdout(0.2), patience: 3,
            metrics: [Metrics.MeanAbsoluteError, Metrics.RootMeanSquaredError]);
        var expected = plan.FitWeighted(x, y, weights, options, token);
        var progress = new BoostingProgress();
        var task = Task.Run(() => plan.FitWithProgress(x, y, progress, weights, options, token), token);
        var completed = 0;
        while (!task.IsCompleted)
        {
            var snapshot = progress.Read();
            Assert.InRange(snapshot.CompletedTrees, completed, boosting.Trees);
            completed = snapshot.CompletedTrees;
            if (snapshot.BestTreeCount is { } best)
            {
                Assert.InRange(best, 0, completed);
                Assert.Equal(expected.EarlyStopping!.Scores[0][completed], snapshot.Score);
                Assert.Equal(expected.EarlyStopping.Scores[0][best], snapshot.BestScore);
            }

            await Task.Delay(5, token).ConfigureAwait(true);
        }

        var actual = await task.ConfigureAwait(true);
        AssertSameModel(expected, actual);
        AssertSameBits(expected.Predict(x), actual.Predict(x));
        Assert.Equal(expected.TreeCount, actual.TreeCount);
        var report = actual.EarlyStopping!;
        Assert.Equal(expected.EarlyStopping!.HeldOutRows, report.HeldOutRows);
        Assert.Equal(2, report.Scores.Count);
        for (var i = 0; i < report.Scores.Count; i++)
        {
            AssertSameBits(expected.EarlyStopping.Scores[i].ToArray(), report.Scores[i].ToArray());
        }

        var last = progress.Read();
        Assert.Equal(report.Scores[0].Count - 1, last.CompletedTrees);
        Assert.Equal(actual.TreeCount, last.BestTreeCount);
        Assert.Equal(report.Scores[0][^1], last.Score);
        Assert.Equal(report.Scores[0][actual.TreeCount], last.BestScore);
    }

    [Fact]
    public void AScoreTiedWithTheInitialPredictionKeepsZeroTrees()
    {
        var progress = new BoostingProgress();
        var plan = Plan.StopEarly(Splits.FromAssignments([0, -1, -1, 0]), patience: 2,
            metrics: [(_, _, _) => 1], higherIsBetter: true);
        var model = plan.FitWithProgress(Column(1, 2, 3, 4), [2, 0, 10, 8], progress, cancellationToken: Token);
        Assert.Equal(0, model.TreeCount);
        var last = progress.Read();
        Assert.Equal(2, last.CompletedTrees);
        Assert.Equal(0, last.BestTreeCount);
        Assert.Equal(1, last.BestScore);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public async Task CancellationDuringAScoreLeavesTheLastWholeRound(int workers)
    {
        var token = Token;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (x, y) = MakeData(8192, 9);
        var progress = new BoostingProgress();
        var primary = 0;
        var secondary = 0;
        var plan = Plan.StopEarly(Splits.Holdout(0.25), metrics: [Measure, (_, _, _) => ++secondary], higherIsBetter: true);
        var task = Task.Run(() => plan.FitWithProgress(x, y, progress,
            options: Options(workers), cancellationToken: stop.Token), stop.Token);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(30), token).ConfigureAwait(true);
            await stop.CancelAsync().ConfigureAwait(true);
            Assert.False(task.IsCompleted);
            Assert.Equal(1, progress.Read().CompletedTrees);
        }
        finally
        {
            release.Set();
        }

        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task).ConfigureAwait(true);
        Assert.Equal(stop.Token, error.CancellationToken);
        Assert.True(task.IsCanceled);
        Assert.Equal(3, primary);
        Assert.Equal(2, secondary);
        var last = progress.Read();
        Assert.Equal(1, last.CompletedTrees);
        Assert.Equal(1, last.BestTreeCount);
        Assert.Equal(2, last.BestScore);

        double Measure(ReadOnlySpan<double> actual, ReadOnlySpan<double> predictions, ReadOnlySpan<double> weights)
        {
            // The first call scores the starting value. Hold the third call inside the second tree's score.
            if (++primary == 3)
            {
                entered.SetResult();
                Assert.True(release.Wait(TimeSpan.FromSeconds(30), token));
            }

            return primary;
        }
    }

    [Fact]
    public void AFailedMetricCannotPublishAPartialRound()
    {
        var progress = new BoostingProgress();
        var failure = new ArithmeticException("Metric failed.");
        var calls = 0;
        var plan = Plan.StopEarly(Splits.Holdout(0.25), metrics: [(_, _, _) => ++calls == 2 ? throw failure : 1]);
        var (x, y) = MakeData(64, 3);
        Assert.Same(failure, Assert.Throws<ArithmeticException>(() =>
            plan.FitWithProgress(x, y, progress, cancellationToken: Token)));
        var last = progress.Read();
        Assert.Equal(BoostingPhase.InitialPrediction, last.Phase);
        Assert.Equal(0, last.CompletedTrees);
        Assert.Equal(1, last.Score);
    }

    [Fact]
    public void OnlyTheMonitorBelongsToOneRun()
    {
        var (x, y) = MakeData(32, 3);
        var plan = Plan;
        var progress = new BoostingProgress();
        var canceled = new CancellationToken(canceled: true);
        var error = Assert.Throws<OperationCanceledException>(() =>
            plan.FitWithProgress(x, y, progress, cancellationToken: canceled));
        Assert.Equal(canceled, error.CancellationToken);
        Assert.Equal(BoostingPhase.Waiting, progress.Read().Phase);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var options = Options(1);
        var weights = y.Select((_, row) => row % 3 == 0 ? 0.0 : 1.0).ToArray();
        var model = plan.FitWithProgress(x, y, progress, weights, options, stop.Token);
        stop.Cancel();
        AssertSameModel(plan.FitWeighted(x, y, weights, options, Token), model);
        var last = progress.Read();
        Assert.Equal(plan.Trees, last.CompletedTrees);
        Assert.Throws<InvalidOperationException>(() =>
            plan.StopEarly(Splits.Holdout(0.2)).FitWithProgress(x, y, progress, cancellationToken: Token));
        Assert.Same(last, progress.Read());
    }
}
