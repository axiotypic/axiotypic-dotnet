// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using static Axiotypic.MachineLearning.SavedFiles;
using static Axiotypic.MachineLearning.Trees.BoostedTreesClassifierTests;
using static Axiotypic.MachineLearning.Trees.BoostedTreesTests;

namespace Axiotypic.MachineLearning.Trees;

public sealed class EarlyStoppingClassifierTests
{
    private const int RowCount = 400;

    private static readonly FitOptions s_options = new() { Seed = 11 };

    private static readonly ValidationScore[] s_both = [ValidationScore.LogLoss, ValidationScore.AveragePrecision];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static BoostedTreesClassifier Plan => Trees(300);

    [Fact]
    public void EveryScoreMustAcceptWeightsEvenWhenOnlyTheFirstCanStopTraining()
    {
        var split = Splits.FromAssignments([-1, -1, 0, 0]);
        ValidationScore[] scores = [ValidationScore.LogLoss, Improving("other", -1, 3)];
        var stopping = Plan.StopEarly(split, scores: scores);
        scores[1] = ValidationScore.AveragePrecision;
        ReadOnlyLists.TryReplaceFirst(stopping.Scores, ValidationScore.BrierScore);
        Assert.Same(ValidationScore.LogLoss, stopping.Scores[0]);
        Assert.Equal("other", stopping.Scores[1].Name);
        Assert.False(stopping.AcceptsWeights);
        IWeightedBinaryClassifier<BoostedTreesClassificationModel> classifier = stopping;
        Assert.False(classifier.AcceptsWeights);
        Assert.False(Pipeline.Start(Transforms.Standardize()).Then(stopping).AcceptsWeights);
        Assert.Throws<NotSupportedException>(() => stopping.FitWeighted(Column(1, 2, 3, 4), [0, 1, 0, 1], [1, 1, 1, 1],
            s_options, Token));
        Assert.True(Plan.StopEarly(split, scores: scores).AcceptsWeights);
    }

    [Fact]
    public void ByDefaultASecondaryScoreCannotStopAnImprovingClassifier()
    {
        var (x, y) = MakeLabels(RowCount, 4);
        var plan = Trees(8).StopEarly(Splits.Holdout(0.25), 2,
            [Improving("loss", -1, 8), Improving("precision", 1, 1)]);
        var monitor = new BoostingProgress();
        var model = plan.FitWithProgress(x, y, monitor, options: s_options, cancellationToken: Token);
        Assert.False(plan.StopOnAnyScore);
        Assert.Equal(8, model.TreeCount);
        Assert.Equal(8, monitor.Read().RetainedTreeCount);
        Assert.Null(model.EarlyStopping!.EndedBy);
        Assert.Equal([8, 1], model.EarlyStopping.BestTreeCounts);
        Assert.Equal(9, model.EarlyStopping.Scores[1].Count);
    }

    [Theory]
    [InlineData("LogLoss")]
    [InlineData("AveragePrecision")]
    public void AScoreAloneKeepsItsBestNumberOfTrees(string name)
    {
        var (x, y) = MakeLabels(RowCount, 4);
        var score = Array.Find(s_both, item => item.Name == name)!;
        var stopping = Plan.StopEarly(Splits.StratifiedHoldout(0.25, y), patience: 20, scores: [score]);
        Assert.Equal([score], stopping.Scores);
        var model = stopping.Fit(x, y, s_options, Token);
        var report = model.EarlyStopping!;
        Assert.Same(score, report.EndedBy);
        Assert.Equal([score], report.Watched);
        Assert.Equal([model.TreeCount], report.BestTreeCounts);
        var values = report.Scores[0];
        var best = score.Best == BestScore.Smallest ? values.Min() : values.Max();
        Assert.InRange(model.TreeCount, 1, 279);
        Assert.Equal(model.TreeCount + 21, values.Count);
        Assert.Equal(model.TreeCount, values.Index().First(item => item.Item == best).Index);

        // Each value is that of a model with so many trees, fitted to the training rows alone.
        int[] heldOut = [.. report.HeldOutRows];
        int[] training = [.. Enumerable.Range(0, RowCount).Except(heldOut)];
        double[] labels = [.. heldOut.Select(row => y[row])];
        foreach (var trees in new[] { 1, model.TreeCount, values.Count - 1 })
        {
            var alone = Trees(trees).Fit(Rows(x, training), [.. training.Select(row => y[row])], s_options, Token);
            var probabilities = alone.PredictProbabilities(Rows(x, heldOut));
            AssertSameBits([name == "LogLoss" ? Metrics.LogLoss(labels, probabilities)
                : Metrics.AveragePrecision(labels, probabilities)], [values[trees]]);
            if (trees == model.TreeCount)
            {
                AssertSameModel(alone, model);
            }
        }

        // The first value is that of the share of positive training rows.
        var share = training.Average(row => y[row]);
        Assert.Equal(name == "LogLoss" ? Metrics.LogLoss(labels, [.. labels.Select(_ => share)]) : labels.Average(), values[0], 1e-14);
    }

    [Theory]
    [InlineData(4, 9, "loss", 4)]
    [InlineData(9, 4, "precision", 4)]
    [InlineData(6, 6, "loss", 6)]
    [InlineData(0, 3, "loss", 0)]
    public void TheFirstScoreToRunOutOfPatienceEndsTheFit(int lossTrees, int precisionTrees, string ended, int kept)
    {
        // Each score improves up to a number of trees and then stays the same.
        var (x, y) = MakeLabels(RowCount, 4);
        var model = Plan.StopEarly(Splits.Holdout(0.25), 5,
            [Improving("loss", -1, lossTrees), Improving("precision", 1, precisionTrees)], stopOnAnyScore: true)
            .Fit(x, y, s_options, Token);
        var report = model.EarlyStopping!;
        Assert.Equal(ended, report.EndedBy!.Name);
        Assert.Equal(kept, model.TreeCount);
        Assert.Equal(kept + 6, report.Scores[0].Count);
        Assert.Equal(kept + 6, report.Scores[1].Count);
        Assert.Equal([Math.Min(lossTrees, kept + 5), Math.Min(precisionTrees, kept + 5)], report.BestTreeCounts);
    }

    [Fact]
    public void NoScoreEndsAFitThatReachesItsLastTree()
    {
        // The first score in the list then decides, although the second improves for longer.
        var (x, y) = MakeLabels(RowCount, 4);
        var model = Trees(7).StopEarly(Splits.Holdout(0.25), 5, [Improving("loss", -1, 3), Improving("precision", 1, 100)])
            .Fit(x, y, s_options, Token);
        Assert.Null(model.EarlyStopping!.EndedBy);
        Assert.Equal(3, model.TreeCount);
        Assert.Equal([3, 7], model.EarlyStopping.BestTreeCounts);

        // Patience that runs out with the last tree still ends the fit.
        var last = Trees(8).StopEarly(Splits.Holdout(0.25), 5, [Improving("loss", -1, 3)]).Fit(x, y, s_options, Token);
        Assert.Equal("loss", last.EarlyStopping!.EndedBy!.Name);
    }

    [Fact]
    public void AHeldOutRowCannotChangeATree()
    {
        var (x, y) = MakeLabels(RowCount, 4);
        var plan = Trees(30).StopEarly(Splits.Holdout(0.25), 30, s_both);
        var before = plan.Fit(x, y, s_options, Token);
        double[] data = [.. Enumerable.Range(0, RowCount).SelectMany(row => Enumerable.Range(0, 4).Select(column => x[row, column]))];
        var changed = (double[])y.Clone();
        foreach (var row in before.EarlyStopping!.HeldOutRows)
        {
            changed[row] = 1 - changed[row];
            data[row * 4] = 1e9;
            data[(row * 4) + 1] = double.NaN;
        }

        var after = plan.Fit(Tensor.Create(data, x.Lengths), changed, s_options, Token);
        Assert.Equal(before.EarlyStopping.HeldOutRows, after.EarlyStopping!.HeldOutRows);
        Assert.NotEqual(before.EarlyStopping.Scores[0], after.EarlyStopping.Scores[0]);
        AssertSameBits([before.StartingLogOdds], [after.StartingLogOdds]);
        var (first, second) = (before.Ensemble, after.Ensemble);
        var trees = Math.Min(before.TreeCount, after.TreeCount);
        Assert.True(before.TreeCount > 1);
        var nodes = trees == 0 ? 0 : trees < before.TreeCount ? first.Roots[trees] : first.Nodes.Length;
        Assert.Equal(first.Nodes[..nodes], second.Nodes[..nodes]);
    }

    [Fact]
    public void TheScoresIgnoreThePositiveWeightAndUseTheRowWeights()
    {
        var (x, y) = MakeLabels(RowCount, 4);
        double[] weights = [.. Enumerable.Range(0, RowCount).Select(row => (double)(row % 3))];
        var model = TreeClassifiers.BoostedTrees(50, positiveWeight: 5, tree: Plan.Tree)
            .StopEarly(Splits.Holdout(0.25), 10, s_both).FitWeighted(x, y, weights, s_options, Token);
        var report = model.EarlyStopping!;
        Assert.DoesNotContain(report.HeldOutRows, row => weights[row] == 0);
        int[] heldOut = [.. report.HeldOutRows];
        var probabilities = model.PredictProbabilities(Rows(x, heldOut));
        double[] labels = [.. heldOut.Select(row => y[row])];
        double[] heldOutWeights = [.. heldOut.Select(row => weights[row])];
        AssertSameBits([Metrics.LogLoss(labels, probabilities, heldOutWeights),
            Metrics.AveragePrecision(labels, probabilities, heldOutWeights)],
            [report.Scores[0][model.TreeCount], report.Scores[1][model.TreeCount]]);
    }

    [Fact]
    public void WeightsActAsCopies()
    {
        var (x, y) = MakeLabels(RowCount, 4, levels: 10);
        double[] weights = [.. Enumerable.Range(0, RowCount).Select(row => (double)((row + (row / 40)) % 3))];
        int[] copies = [.. Enumerable.Range(0, RowCount).SelectMany(row => Enumerable.Repeat(row, (int)weights[row]))];
        int[] assignments = [.. Enumerable.Range(0, RowCount).Select(row => row % 4 == 0 ? 0 : -1)];
        var plan = TreeClassifiers.BoostedTrees(100, 0.2, tree: Plan.Tree);
        var weighted = plan.StopEarly(Splits.FromAssignments(assignments), 10, s_both).FitWeighted(x, y, weights, s_options, Token);
        var repeated = plan.StopEarly(Splits.FromAssignments([.. copies.Select(row => assignments[row])]), 10, s_both)
            .Fit(Rows(x, copies), [.. copies.Select(row => y[row])], s_options, Token);
        Assert.True(repeated.TreeCount > 1);
        Assert.Equal(repeated.TreeCount, weighted.TreeCount);
        Assert.Equal(repeated.EarlyStopping!.EndedBy, weighted.EarlyStopping!.EndedBy);
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(repeated.EarlyStopping.Scores[i].Count, weighted.EarlyStopping.Scores[i].Count);
            foreach (var (expected, actual) in repeated.EarlyStopping.Scores[i].Zip(weighted.EarlyStopping.Scores[i]))
            {
                Assert.Equal(expected, actual, 1e-9);
            }
        }

        // Weights of 1 change nothing, bit for bit.
        var holdout = plan.StopEarly(Splits.Holdout(0.25), 10);
        AssertSameModel(holdout.Fit(x, y, s_options, Token),
            holdout.FitWeighted(x, y, [.. y.Select(_ => 1.0)], s_options, Token));
    }

    [Fact]
    public void OtherLabelsAndDecisionScoresWork()
    {
        var (x, y) = MakeLabels(RowCount, 4);
        double[] labels = [.. y.Select(label => label == 1 ? 7.0 : -1)];
        var rule = new LabelRule(7, -1, 0.3);
        var plan = TreeClassifiers.BoostedTrees(50, labelRule: rule, tree: Plan.Tree);
        ValidationScore[] scores = [ValidationScore.BalancedAccuracy(rule), .. s_both];
        var model = plan.StopEarly(Splits.Holdout(0.25), 10, scores).Fit(x, labels, s_options, Token);
        Assert.Equal(rule, model.LabelRule);
        Assert.Equal(0.5, model.EarlyStopping!.Scores[0][0]);
        Assert.True(model.EarlyStopping.Scores[0].Max() > 0.6);
        var error = Assert.Throws<ArgumentException>(() => plan.StopEarly(Splits.Holdout(0.25), 10,
            [ValidationScore.BalancedAccuracy(new LabelRule())]));
        Assert.Equal("scores", error.ParamName);
    }

    [Fact]
    public void CrossValidationHoldsOutPartOfEachFoldButRefusesASplitWithLabels()
    {
        var (x, y) = MakeLabels(RowCount, 4);
        var split = Splits.StratifiedKFold(4, y);
        var result = Validation.CrossValidate(Plan.StopEarly(Splits.Holdout(0.2), 10, s_both), x, y, split, Metrics.LogLoss,
            s_options, Token);
        Assert.InRange(result.PooledScore, 0.1, Metrics.LogLoss(y, [.. y.Select(_ => y.Average())]));
        var error = Assert.Throws<ArgumentException>(() => Validation.CrossValidate(
            Plan.StopEarly(Splits.StratifiedHoldout(0.2, y), 10), x, y, split, Metrics.LogLoss, s_options, Token));
        Assert.Contains("400 rows, but the data have 300", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidRequestsAreRefused()
    {
        var (x, y) = MakeLabels(RowCount, 4);
        var holdout = Splits.Holdout(0.25);
        Assert.Throws<ArgumentException>(() => Plan.StopEarly(Splits.KFold(3)));
        Assert.Throws<ArgumentException>(() => Plan.StopEarly(holdout, scores: []));
        Assert.Throws<ArgumentException>(() => Plan.StopEarly(holdout, scores: [null!]));
        Assert.Throws<ArgumentException>(() => Plan.StopEarly(holdout, scores: [ValidationScore.LogLoss, ValidationScore.LogLoss]));
        var several = Assert.Throws<ArgumentException>("scores",
            () => Plan.StopEarly(holdout, scores: [ValidationScore.LogLoss, ValidationScore.MulticlassAccuracy]));
        Assert.StartsWith("The score 'Accuracy' needs a classifier with several declared classes.", several.Message,
            StringComparison.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>(() => Plan.StopEarly(holdout, patience: 0));

        // The rows to train on, and then those held out, are all negative.
        var x4 = Column(1, 2, 3, 4);
        var split = Splits.FromAssignments([-1, -1, 0, 0]);
        var oneLabel = Assert.Throws<ArgumentException>(() => Plan.StopEarly(split).Fit(x4, [0, 0, 0, 1], s_options, Token));
        Assert.Equal("targets", oneLabel.ParamName);
        var undefined = Assert.Throws<InvalidOperationException>(() =>
            Plan.StopEarly(split, scores: s_both).Fit(x4, [0, 1, 0, 0], s_options, Token));
        Assert.Contains("'AveragePrecision' is undefined after 0 trees", undefined.Message, StringComparison.Ordinal);

        // The log loss alone needs no positive row.
        Assert.NotNull(Plan.StopEarly(split).Fit(x4, [0, 1, 0, 0], s_options, Token).EarlyStopping);
        Assert.Equal("weights", Assert.Throws<ArgumentException>(() =>
            Plan.StopEarly(split).FitWeighted(x4, [0, 1, 0, 1], [1, 1, 0, 0], s_options, Token)).ParamName);
        Assert.Throws<NotSupportedException>(() => Plan.StopEarly(split, scores: [Improving("loss", -1, 3)])
            .FitWeighted(x4, [0, 1, 0, 1], [1, 1, 1, 1], s_options, Token));
        Assert.Throws<ArgumentException>(() => Plan.StopEarly(split).Fit(x4, [0, 1, 0, 2], s_options, Token));
        Assert.Throws<ArgumentException>(() => Plan.StopEarly(split).Fit(x, y, s_options, Token));
        Assert.Throws<OperationCanceledException>(() => Plan.StopEarly(holdout).Fit(x, y, s_options, new CancellationToken(true)));
    }

    private static BoostedTreesClassifier Trees(int trees) => TreeClassifiers.BoostedTrees(trees, 0.2,
        tree: TreeRegressors.RegressionTree(maxLeaves: 8, minRowsPerLeaf: 5), rowShare: 0.7, columnShare: 0.7);

    // A score that moves by one step in its better direction for so many trees.
    private static ValidationScore Improving(string name, int step, int trees)
    {
        var calls = 0;
        return new ValidationScore(name, (_, _) => step * Math.Min(calls++, trees),
            step < 0 ? BestScore.Smallest : BestScore.Largest);
    }
}
