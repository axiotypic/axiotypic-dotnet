// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using static Axiotypic.MachineLearning.SavedFiles;
using static Axiotypic.MachineLearning.Trees.BoostedTreesClassifierTests;
using static Axiotypic.MachineLearning.Trees.BoostedTreesTests;

namespace Axiotypic.MachineLearning.Trees;

public sealed class ClassifierProgressTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static FitOptions Options(int workers) => new() { Seed = 1369, MaxDegreeOfParallelism = workers };

    private static BoostedTreesClassifier Plan => TreeClassifiers.BoostedTrees(8, 0.5,
        tree: TreeRegressors.RegressionTree(maxLeaves: 2));

    [Fact]
    public void TheSecondMetricStopsTheFitWhileTheFirstStillImproves()
    {
        var progress = new BoostingProgress();
        var previous = new List<BoostingSnapshot>();
        var precision = new ValidationScore("precision", (labels, probabilities) =>
        {
            previous.Add(progress.Read());
            return Metrics.AveragePrecision(labels, probabilities);
        }, BestScore.Largest, input: ScoreInput.Probabilities);
        var plan = Plan.StopEarly(Splits.FromAssignments([0, -1, -1, 0]), patience: 2,
            scores: [ValidationScore.LogLoss, precision], stopOnAnyScore: true);
        var model = plan.FitWithProgress(Column(1, 2, 3, 4), [0, 0, 1, 1], progress, options: Options(1),
            cancellationToken: Token);

        // One split ranks both held-out rows correctly. Later trees only improve the probabilities.
        var report = model.EarlyStopping!;
        Assert.Equal([0.5, 1, 1, 1], report.Scores[1]);
        Assert.Same(precision, report.EndedBy);
        Assert.Equal([3, 1], report.BestTreeCounts);
        Assert.Equal(1, model.TreeCount);

        Assert.Equal(ValidationScore.LogLoss.Name, progress.Read().ScoreName);
        Assert.Equal(model.TreeCount, progress.Read().RetainedTreeCount);
        Assert.All(previous, snapshot => Assert.Null(snapshot.RetainedTreeCount));
        Assert.Equal(4, previous.Count);
        var preparing = previous[0];
        Assert.Equal(BoostingPhase.Preparing, preparing.Phase);
        Assert.Equal(0, preparing.CompletedTrees);
        Assert.Null(preparing.Score);
        Assert.Null(preparing.BestTreeCount);
        Assert.Null(preparing.BestScore);
        previous.Add(progress.Read());
        for (var trees = 0; trees <= 3; trees++)
        {
            var snapshot = previous[trees + 1];
            Assert.Equal(trees == 0 ? BoostingPhase.InitialPrediction : BoostingPhase.TreeCompleted, snapshot.Phase);
            Assert.Equal(8, snapshot.TreeLimit);
            Assert.Equal(trees, snapshot.CompletedTrees);
            Assert.Equal(trees, snapshot.BestTreeCount);
            Assert.Equal(report.Scores[0][trees], snapshot.Score);
            Assert.Equal(snapshot.Score, snapshot.BestScore);
        }
    }

    [Fact]
    public void AScoreTiedWithRoundZeroCanWinAtTheTreeLimit()
    {
        var progress = new BoostingProgress();
        var calls = 0;
        var tied = new ValidationScore("tie then decline", (_, _) => ++calls <= 2 ? 1 : 0, BestScore.Largest);
        var plan = Plan.StopEarly(Splits.FromAssignments([0, -1, -1, 0]), patience: 10,
            scores: [tied, ValidationScore.LogLoss]);
        var model = plan.FitWithProgress(Column(1, 2, 3, 4), [0, 0, 1, 1], progress, cancellationToken: Token);
        Assert.Null(model.EarlyStopping!.EndedBy);
        Assert.Equal([0, 8], model.EarlyStopping.BestTreeCounts);
        Assert.Equal(0, model.TreeCount);
        var last = progress.Read();
        Assert.Equal(plan.Plan.Trees, last.CompletedTrees);
        Assert.Equal(0, last.Score);
        Assert.Equal(0, last.BestTreeCount);
        Assert.Equal(1, last.BestScore);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(4, false)]
    [InlineData(4, true)]
    public void MonitoringPreservesEveryTreePredictionAndScore(int workers, bool weighted)
    {
        // Even after holding out and sampling rows, the root split has enough work to use several workers.
        var (x, y) = MakeLabels(6144, 12);
        double[]? weights = weighted ? [.. y.Select((_, row) => (double)(row % 7))] : null;
        var options = Options(workers);
        var plan = TreeClassifiers.BoostedTrees(4, 0.2, positiveWeight: 2, labelRule: new LabelRule(threshold: 0.7),
            tree: TreeRegressors.RegressionTree(maxLeaves: 4), rowShare: 0.8, columnShare: 0.8);
        var expected = weights is null ? plan.Fit(x, y, options, Token) : plan.FitWeighted(x, y, weights, options, Token);
        var progress = new BoostingProgress();
        var actual = plan.FitWithProgress(x, y, progress, weights, options, Token);
        CompareModels(expected, actual);
        var last = progress.Read();
        Assert.Equal(BoostingPhase.TreeCompleted, last.Phase);
        Assert.Equal(plan.Trees, last.TreeLimit);
        Assert.Equal(plan.Trees, last.CompletedTrees);
        Assert.Null(last.Score);
        Assert.Null(last.BestScore);
        Assert.Null(last.BestTreeCount);

        var stopping = plan.StopEarly(Splits.Holdout(0.2), patience: 3,
            scores: [ValidationScore.AveragePrecision, ValidationScore.LogLoss]);
        expected = weights is null ? stopping.Fit(x, y, options, Token) : stopping.FitWeighted(x, y, weights, options, Token);
        progress = new BoostingProgress();
        actual = stopping.FitWithProgress(x, y, progress, weights, options, Token);
        CompareModels(expected, actual);
        var report = actual.EarlyStopping!;
        Assert.Equal(expected.EarlyStopping!.HeldOutRows, report.HeldOutRows);
        Assert.Same(expected.EarlyStopping.EndedBy, report.EndedBy);
        Assert.Equal(expected.EarlyStopping.BestTreeCounts, report.BestTreeCounts);
        Assert.Equal(2, report.Scores.Count);
        for (var i = 0; i < report.Scores.Count; i++)
        {
            AssertSameBits(expected.EarlyStopping.Scores[i].ToArray(), report.Scores[i].ToArray());
        }

        last = progress.Read();
        var scores = report.Scores[0];
        Assert.Equal(scores.Count - 1, last.CompletedTrees);
        Assert.Equal(scores[^1], last.Score);
        Assert.Equal(report.BestTreeCounts[0], last.BestTreeCount);
        Assert.Equal(scores.Max(), last.BestScore);

        void CompareModels(BoostedTreesClassificationModel plain, BoostedTreesClassificationModel monitored)
        {
            AssertSameModel(plain, monitored);
            Assert.Equal(plain.TreeCount, monitored.TreeCount);
            AssertSameBits(plain.PredictProbabilities(x), monitored.PredictProbabilities(x));
            AssertSameBits(plain.PredictLabels(x), monitored.PredictLabels(x));
        }
    }

    [Fact]
    public void AReaderCanSkipAllTheTrees()
    {
        var progress = new BoostingProgress();
        BoostingSnapshot? initial = null;
        var calls = 0;
        var score = new ValidationScore("increasing", (_, _) =>
        {
            if (++calls == 2)
            {
                // Other tests can keep the thread pool busy for longer than any limit, so give the reader a thread.
                var reader = new Thread(() => initial = progress.Read()) { IsBackground = true };
                reader.Start();
                Assert.True(reader.Join(TimeSpan.FromSeconds(30)));
            }

            return calls;
        }, BestScore.Largest);
        var (x, y) = MakeLabels(64, 4);
        var plan = Plan.StopEarly(Splits.Holdout(0.25), scores: [score]);

        // Keep the snapshot and leave the monitor unread until the fit returns.
        var model = plan.FitWithProgress(x, y, progress, options: Options(1), cancellationToken: Token);
        Assert.NotNull(initial);
        Assert.Equal(BoostingPhase.InitialPrediction, initial.Phase);
        Assert.Equal(0, initial.CompletedTrees);
        Assert.Equal(1, initial.Score);
        Assert.Equal(8, model.TreeCount);
        Assert.Equal(model.TreeCount, progress.Read().CompletedTrees);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnInterruptedSecondMetricLeavesThePreviousRoundIntact(bool cancel)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var failure = new ArithmeticException("Score failed.");
        var progress = new BoostingProgress();
        BoostingSnapshot? previous = null;
        var calls = 0;
        var interrupt = new ValidationScore("interrupt", (_, _) =>
        {
            // Round zero and the first tree have both been scored. Interrupt the last score of tree two.
            if (++calls == 3)
            {
                previous = progress.Read();
                if (!cancel)
                {
                    throw failure;
                }

                stop.Cancel();
            }

            return calls;
        }, BestScore.Largest);
        var plan = Plan.StopEarly(Splits.Holdout(0.2), scores: [ValidationScore.LogLoss, interrupt]);
        var (x, y) = MakeLabels(8192, 12);
        BoostedTreesClassificationModel? model = null;
        void Fit() => model = plan.FitWithProgress(x, y, progress, options: Options(4), cancellationToken: stop.Token);

        if (cancel)
        {
            var error = Assert.Throws<OperationCanceledException>(Fit);
            Assert.Equal(stop.Token, error.CancellationToken);
        }
        else
        {
            Assert.Same(failure, Assert.Throws<ArithmeticException>(Fit));
        }

        Assert.Null(model);
        Assert.Equal(3, calls);
        Assert.Same(previous, progress.Read());
        Assert.Equal(1, progress.Read().CompletedTrees);
    }

    [Fact]
    public void APreCanceledCallLeavesTheMonitorFreeForOneFit()
    {
        var progress = new BoostingProgress();
        var (x, y) = MakeLabels(64, 4);
        var plan = Plan;
        var stopping = plan.StopEarly(Splits.Holdout(0.25));
        var canceled = new CancellationToken(canceled: true);
        Assert.Throws<OperationCanceledException>(() => plan.FitWithProgress(x, y, progress, cancellationToken: canceled));
        Assert.Throws<OperationCanceledException>(() => stopping.FitWithProgress(x, y, progress, cancellationToken: canceled));
        Assert.Equal(BoostingPhase.Waiting, progress.Read().Phase);
        plan.FitWithProgress(x, y, progress, cancellationToken: Token);
        var last = progress.Read();
        Assert.Throws<InvalidOperationException>(() => stopping.FitWithProgress(x, y, progress, cancellationToken: Token));
        Assert.Same(last, progress.Read());
    }

    [Fact]
    public void WeightedMonitoringStillRequiresEveryScoreToAcceptWeights()
    {
        var plan = Plan.StopEarly(Splits.FromAssignments([0, -1, -1, 0]),
            scores: [ValidationScore.LogLoss, new ValidationScore("constant", (_, _) => 1, BestScore.Smallest)]);
        var progress = new BoostingProgress();
        Assert.Throws<NotSupportedException>(() => plan.FitWithProgress(Column(1, 2, 3, 4), [0, 0, 1, 1], progress,
            [1, 2, 2, 1], cancellationToken: Token));
        Assert.Equal(BoostingPhase.Preparing, progress.Read().Phase);
    }
}
