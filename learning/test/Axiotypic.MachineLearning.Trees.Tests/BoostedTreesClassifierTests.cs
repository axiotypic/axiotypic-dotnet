// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;
using static Axiotypic.MachineLearning.SavedFiles;
using static Axiotypic.MachineLearning.Trees.BoostedTreesTests;

namespace Axiotypic.MachineLearning.Trees;

public sealed class BoostedTreesClassifierTests
{
    // Set before the first run: how far a weight can be from the same number of copies, in log odds and in probability.
    private const double CopyTolerance = 1e-9;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void EachTreeMovesTheLogOddsByTheSlopeOverTheCurvature()
    {
        // The first tree moves the log odds from 0 by half of 2. The probability of the positive rows is then 1 / (1 + exp(−1)),
        // and the second tree moves them by half of 1 + exp(−1).
        var plan = TreeClassifiers.BoostedTrees(trees: 2, learningRate: 0.5, tree: TreeRegressors.RegressionTree(maxLeaves: 2));
        var x = Column(1, 2, 3, 4);
        var model = plan.Fit(x, [0, 0, 1, 1], cancellationToken: Token);
        var end = 1.5 + (0.5 * Math.Exp(-1));
        Assert.Equal(0, model.StartingLogOdds);
        Assert.Equal(2, model.TreeCount);
        AssertClose([-end, -end, end, end], model.PredictLogOdds(x), 1e-14);
        AssertClose([.. model.PredictLogOdds(x).Select(value => 1 / (1 + Math.Exp(-value)))], model.PredictProbabilities(x), 1e-15);

        // A leaf with slope S and curvature C gains S² / C. The first tree has S = 1 and C = 1/2 in both leaves. The second has
        // S = 2(1 − p) and C = 2p(1 − p), which give 2(1 − p) / p = 2 exp(−1).
        AssertClose([4 + (4 * Math.Exp(-1))], model.TotalGains.ToArray(), 1e-14);
        Assert.Equal([2], model.SplitCounts.ToArray());
        Assert.Null(model.EarlyStopping);
    }

    [Theory]
    [InlineData(2_000, 2, 1)]
    [InlineData(7, 3, 1)]
    [InlineData(7, 3, 4)]
    public void AModelWithoutTreesPredictsTheShareOfPositiveRows(int rows, int positives, double positiveWeight)
    {
        // Another row of each label is held out. The score never improves, so the model keeps no tree.
        double[] y = [.. Enumerable.Range(0, rows).Select(row => row < positives ? 1.0 : 0), 0, 1];
        double[] x = [.. Enumerable.Range(0, rows + 2)];
        int[] assignments = [.. Enumerable.Range(0, rows + 2).Select(row => row < rows ? -1 : 0)];
        var never = new ValidationScore("never better", (_, _) => 1, BestScore.Smallest);
        var model = TreeClassifiers.BoostedTrees(5, positiveWeight: positiveWeight)
            .StopEarly(Splits.FromAssignments(assignments), 1, [never]).Fit(Column(x), y, cancellationToken: Token);
        Assert.Equal(0, model.TreeCount);
        var share = positives * positiveWeight / ((positives * positiveWeight) + rows - positives);
        AssertClose([share, share], model.PredictProbabilities(Column(-5, double.NaN)), 1e-15);
        AssertClose([Math.Log(share / (1 - share))], [model.StartingLogOdds], 1e-13);

        // Trees that cannot split leave it at that share.
        var constant = TreeClassifiers.BoostedTrees(5, positiveWeight: positiveWeight).Fit(
            Column([.. Enumerable.Repeat(3.0, rows)]), y[..rows], cancellationToken: Token);
        AssertClose([share], constant.PredictProbabilities(Column(3)), 1e-15);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    public void APositiveWeightActsAsCopiesOfEachPositiveRow(int minRowsPerLeaf)
    {
        // Few values, so both fits have the same bins. With a limit of 1 row, no limit counts rows.
        var (x, y) = MakeLabels(600, 4, levels: 9);
        int[] copies = [.. Enumerable.Range(0, y.Length).SelectMany(row => Enumerable.Repeat(row, y[row] == 1 ? 3 : 1))];
        double[] copied = [.. copies.Select(row => y[row])];
        var tree = TreeRegressors.RegressionTree(maxLeaves: 6, minRowsPerLeaf: minRowsPerLeaf);
        var plan = TreeClassifiers.BoostedTrees(40, 0.2, positiveWeight: 3, tree: tree);
        var plain = TreeClassifiers.BoostedTrees(40, 0.2, tree: tree);
        var weighted = plan.Fit(x, y, cancellationToken: Token);
        var repeated = plain.Fit(Rows(x, copies), copied, cancellationToken: Token);
        AssertClose(repeated.PredictLogOdds(x), weighted.PredictLogOdds(x), CopyTolerance);
        AssertClose(repeated.PredictProbabilities(x), weighted.PredictProbabilities(x), CopyTolerance);
        Assert.Equal(repeated.SplitCounts.ToArray(), weighted.SplitCounts.ToArray());

        // Row weights do the same, bit for bit, and multiply with it.
        AssertSameModel(weighted, plain.FitWeighted(x, y, [.. y.Select(label => label == 1 ? 3.0 : 1)], cancellationToken: Token));
        AssertSameModel(weighted, plan.FitWeighted(x, y, [.. y.Select(_ => 1.0)], cancellationToken: Token));
        AssertSameModel(weighted, TreeClassifiers.BoostedTrees(40, 0.2, positiveWeight: 1.5, tree: tree)
            .FitWeighted(x, y, [.. y.Select(label => label == 1 ? 2.0 : 1)], cancellationToken: Token));

        // The test must be able to fail. Without the weight, the probabilities are much lower, and close to the real share.
        var (high, right) = (weighted.PredictProbabilities(x).Average(), plain.Fit(x, y, cancellationToken: Token)
            .PredictProbabilities(x).Average());
        Assert.Equal(y.Average(), right, 0.01);
        Assert.True(high > right + 0.1);
    }

    [Fact]
    public void AWeightActsAsCopiesWhenSplitsHaveEqualGains()
    {
        // Small samples of few values often have two splits with the same gain. Rounding must not choose between them.
        const int Count = 60;
        var tree = TreeRegressors.RegressionTree(maxLeaves: 6);
        var plan = TreeClassifiers.BoostedTrees(5, 0.2, positiveWeight: 3, tree: tree);
        var plain = TreeClassifiers.BoostedTrees(5, 0.2, tree: tree);
        for (var seed = 0UL; seed < 200; seed++)
        {
            var random = new Philox(seed);
            var x = Tensor.Create<double>([.. Enumerable.Range(0, Count * 4).Select(_ => Math.Floor(3 * random.NextDouble()))], [Count, 4]);
            double[] y = [0, 1, .. Enumerable.Range(2, Count - 2).Select(_ => random.NextDouble() < 0.4 ? 1.0 : 0)];
            int[] copies = [.. Enumerable.Range(0, Count).SelectMany(row => Enumerable.Repeat(row, y[row] == 1 ? 3 : 1))];
            var weighted = plan.Fit(x, y, cancellationToken: Token);
            var repeated = plain.Fit(Rows(x, copies), [.. copies.Select(row => y[row])], cancellationToken: Token);
            AssertClose(repeated.PredictLogOdds(x), weighted.PredictLogOdds(x), CopyTolerance);
            Assert.Equal(repeated.SplitCounts.ToArray(), weighted.SplitCounts.ToArray());
        }
    }

    [Fact]
    public void ASplitThatGainsNothingDoesNotCount()
    {
        // Both values of the feature have the same share of positive rows, in groups of different sizes.
        var plan = TreeClassifiers.BoostedTrees(1, tree: TreeRegressors.RegressionTree(maxLeaves: 2));
        for (var size = 2; size <= 9; size++)
        {
            for (var positives = 1; positives < size; positives++)
            {
                foreach (var (low, high) in new[] { (1, 1), (1, 2), (3, 1), (2, 5) })
                {
                    var rows = Enumerable.Range(0, size * (low + high));
                    var x = Column([.. rows.Select(row => row < size * low ? 0.0 : 1)]);
                    double[] y = [.. rows.Select(row => row % size < positives ? 1.0 : 0)];
                    Assert.Equal(0, plan.Fit(x, y, cancellationToken: Token).SplitCounts[0]);

                    // With one positive row fewer on the left, a split gains something.
                    y[0] = 0;
                    Assert.Equal(1, plan.Fit(x, y, cancellationToken: Token).SplitCounts[0]);
                }
            }
        }
    }

    [Fact]
    public void RowWeightsActAsCopiesUnderEveryLimit()
    {
        var (x, y) = MakeLabels(300, 3, levels: 12);
        double[] weights = [.. Enumerable.Range(0, y.Length).Select(row => (double)(row % 4))];
        int[] copies = [.. Enumerable.Range(0, y.Length).SelectMany(row => Enumerable.Repeat(row, row % 4))];
        var plan = TreeClassifiers.BoostedTrees(20, 0.3, positiveWeight: 2, tree: TreeRegressors.RegressionTree(maxLeaves: 6,
            minRowsPerLeaf: 9, minGain: 0.01, l1Penalty: 0.1, l2Penalty: 0.5));
        Assert.True(plan.AcceptsWeights);
        var weighted = plan.FitWeighted(x, y, weights, cancellationToken: Token);
        var repeated = plan.Fit(Rows(x, copies), [.. copies.Select(row => y[row])], cancellationToken: Token);
        Assert.Equal(repeated.SplitCounts.ToArray(), weighted.SplitCounts.ToArray());
        AssertClose(repeated.PredictLogOdds(x), weighted.PredictLogOdds(x), CopyTolerance);
        AssertClose(repeated.TotalGains.ToArray(), weighted.TotalGains.ToArray(), 1e-7);
    }

    [Fact]
    public void TheRowLimitCountsRowsAndNotCurvature()
    {
        // The best cut would separate two rows. The limit leaves only the middle one, although every curvature is below 1/4.
        var x = Column(1, 2, 3, 4, 5, 6);
        double[] y = [1, 1, 0, 0, 0, 0];
        var free = TreeClassifiers.BoostedTrees(1, 1, tree: TreeRegressors.RegressionTree(2)).Fit(x, y, cancellationToken: Token);
        var limited = TreeClassifiers.BoostedTrees(1, 1, tree: TreeRegressors.RegressionTree(2, minRowsPerLeaf: 3))
            .Fit(x, y, cancellationToken: Token);
        Assert.Equal(2, CountEqualToFirst(free.PredictLogOdds(x)));
        Assert.Equal(3, CountEqualToFirst(limited.PredictLogOdds(x)));
    }

    [Fact]
    public void ALeafNeedsSomeCurvature()
    {
        // With one positive row in 2,000, each row has a curvature of 1/2000 × 1999/2000. Two rows have a little less than 0.001,
        // so the leaf of the positive row needs three.
        double[] x = [.. Enumerable.Range(0, 2_000)];
        double[] y = [.. x.Select(value => value == 0 ? 1.0 : 0)];
        var plan = TreeClassifiers.BoostedTrees(1, 1, tree: TreeRegressors.RegressionTree(maxLeaves: 2));
        var model = plan.Fit(Column(x), y, cancellationToken: Token);
        Assert.Equal(1, model.SplitCounts[0]);
        var predictions = model.PredictLogOdds(Column(x));

        // The bins do not separate every value.
        Assert.InRange(CountEqualToFirst(predictions), 3, 16);
        Assert.InRange(predictions[0] - model.StartingLogOdds, 1, 1_000);
    }

    [Fact]
    public void MoreTreesLowerTheTrainingLoss()
    {
        var (x, y) = MakeLabels(400, 4);
        int[] counts = [1, 5, 25, 125];
        double[] losses = [.. counts.Select(trees => Metrics.LogLoss(y, TreeClassifiers.BoostedTrees(trees,
            tree: TreeRegressors.RegressionTree(maxLeaves: 8, minRowsPerLeaf: 5)).Fit(x, y, cancellationToken: Token)
            .PredictProbabilities(x)))];
        Assert.Equal(losses.OrderDescending(), losses);
        Assert.True(losses[^1] < losses[0] / 2);
    }

    [Fact]
    public void MissingValuesFollowTheSideThatLowersTheLoss()
    {
        var x = Column(1, 2, 3, 4, double.NaN, double.NaN);
        var plan = TreeClassifiers.BoostedTrees(1, 1, tree: TreeRegressors.RegressionTree(maxLeaves: 2));
        Assert.True(plan.AcceptsMissingFeatures);
        var probabilities = plan.Fit(x, [0, 0, 1, 1, 1, 1], cancellationToken: Token).PredictProbabilities(Column(1, 4, double.NaN));
        Assert.True(probabilities[0] < 0.5);
        Assert.Equal(probabilities[1], probabilities[2]);
        var reversed = plan.Fit(x, [0, 0, 1, 1, 0, 0], cancellationToken: Token).PredictProbabilities(Column(1, 4, double.NaN));
        Assert.Equal(reversed[0], reversed[2]);
    }

    [Fact]
    public void AnyNumberOfWorkersGivesTheSameModel()
    {
        var (x, y) = MakeLabels(12_000, 5);
        var plan = TreeClassifiers.BoostedTrees(5, positiveWeight: 2, rowShare: 0.8, columnShare: 0.7);
        var one = plan.Fit(x, y, new FitOptions { Seed = 3 }, Token);
        AssertSameModel(one, plan.Fit(x, y, new FitOptions { Seed = 3, MaxDegreeOfParallelism = 4 }, Token));
        Assert.NotEqual(one.PredictLogOdds(x), plan.Fit(x, y, new FitOptions { Seed = 4 }, Token).PredictLogOdds(x));
    }

    [Fact]
    public void AnyNumberOfWorkersGivesTheSameModelWhenGainsAreEqual()
    {
        // Each of the last three columns is one of the first three in reverse.
        var (columns, y) = MakeLabels(12_000, 3, levels: 5);
        var largest = columns.Max();
        var x = Tensor.Create<double>([.. Enumerable.Range(0, 12_000 * 6).Select(i => i % 6 < 3 ? columns[i / 6, i % 6]
            : largest - columns[i / 6, (i % 6) - 3])], [12_000, 6]);
        var plan = TreeClassifiers.BoostedTrees(5);
        var one = plan.Fit(x, y, new FitOptions { MaxDegreeOfParallelism = 1 }, Token);
        AssertSameModel(one, plan.Fit(x, y, new FitOptions { MaxDegreeOfParallelism = 8 }, Token));
    }

    [Fact]
    public void TheRuleTurnsAProbabilityIntoALabel()
    {
        // The probability is that of the label 7. Changing the rule changes only the labels.
        var x = Column(1, 2, 3, 4);
        double[] y = [7, 7, -1, -1];
        var tree = TreeRegressors.RegressionTree(maxLeaves: 2);
        var usual = TreeClassifiers.BoostedTrees(1, 1, labelRule: new LabelRule(7, -1), tree: tree).Fit(x, y, cancellationToken: Token);
        var strict = TreeClassifiers.BoostedTrees(1, 1, labelRule: new LabelRule(7, -1, 0.9), tree: tree)
            .Fit(x, y, cancellationToken: Token);
        AssertClose([0.880797, 0.880797, 0.119203, 0.119203], usual.PredictProbabilities(x), 5e-7);
        AssertSameBits(usual.PredictLogOdds(x), strict.PredictLogOdds(x));
        Assert.Equal([7.0, 7, -1, -1], usual.PredictLabels(x));
        Assert.Equal([-1.0, -1, -1, -1], strict.PredictLabels(x));
        Assert.Throws<ArgumentException>(() => TreeClassifiers.BoostedTrees().Fit(x, y, cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => TreeClassifiers.BoostedTrees().Fit(x, [1, 1, 1, 1], cancellationToken: Token));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0.1)]
    public void ManyLargeStepsStayFinite(double learningRate)
    {
        // The labels follow the first column except in a few rows. Without penalties, the log odds grow with every tree.
        var (x, _) = MakeLabels(200, 3);
        double[] y = [.. Enumerable.Range(0, 200).Select(row => (x[row, 0] > 0.5) == (row % 40 != 0) ? 1.0 : 0)];
        var model = TreeClassifiers.BoostedTrees(1_500, learningRate).Fit(x, y, cancellationToken: Token);
        Assert.True(TensorPrimitives.IsFiniteAll<double>(model.PredictLogOdds(x)));
        Assert.All(model.PredictProbabilities(x), value => Assert.InRange(value, 0, 1));
        Assert.Equal(y, model.PredictLabels(x));
    }

    [Theory]
    [InlineData(1e300)]
    [InlineData(1e-300)]
    public void VeryLargeAndSmallWeightsStayInRange(double size)
    {
        var x = Column(1, 2, 3, 4);
        double[] weights = [size, size, size, 3 * size];
        var model = TreeClassifiers.BoostedTrees(1, 1, tree: TreeRegressors.RegressionTree(maxLeaves: 2))
            .FitWeighted(x, [0, 0, 1, 1], weights, cancellationToken: Token);
        AssertClose([Math.Log(2)], [model.StartingLogOdds], 1e-14);

        // The limits are total weights, so the small ones leave no room for a split. With the large ones, each leaf moves by the
        // inverse of the probability of its label, which starts at 2/3 or 1/3.
        double[] expected = size > 1 ? [-3, -3, 1.5, 1.5] : [0, 0, 0, 0];
        AssertClose([.. expected.Select(move => Math.Log(2) + move)], model.PredictLogOdds(x), 1e-12);
    }

    [Fact]
    public void AWeightOutsideTheDoubleRangeIsRefused()
    {
        var x = Column(1, 2);
        Assert.Throws<OverflowException>(() => TreeClassifiers.BoostedTrees(positiveWeight: 1e200).FitWeighted(x, [0, 1],
            [1, 1e200], cancellationToken: Token));
        Assert.Throws<OverflowException>(() => TreeClassifiers.BoostedTrees(positiveWeight: 1e-200).FitWeighted(x, [0, 1],
            [1, 1e-200], cancellationToken: Token));
    }

    [Fact]
    public void PredictionReadsStridedRowsAndDoesNotAllocate()
    {
        double[] data = [7, 1, double.PositiveInfinity, 7, 2, 0, 7, 3, 0, 7, 4, 0];
        var x = new ReadOnlyTensorSpan<double>(data, [4, 2], [3, 1]);
        var model = TreeClassifiers.BoostedTrees(1, 1).FitSpan(x, [0, 0, 1, 1], cancellationToken: Token);
        var output = new double[4];
        model.PredictLogOddsInto(x, output);
        Assert.Equal([-2.0, -2, 2, 2], output);
        var allocated = AllocationCounter.Allocated(() =>
        {
            model.PredictProbabilitiesInto(new ReadOnlyTensorSpan<double>(data, [4, 2], [3, 1]), output);
            return output;
        });
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void CrossValidationFitsEachFoldAloneAndPassesOnTheWeights()
    {
        var (x, y) = MakeLabels(160, 3);
        var plan = TreeClassifiers.BoostedTrees(20, rowShare: 0.8, tree: TreeRegressors.RegressionTree(minRowsPerLeaf: 5));
        var options = new FitOptions { Seed = 4, MaxDegreeOfParallelism = 3 };
        var split = Splits.StratifiedKFold(4, y);
        double[] weights = [.. y.Select((_, row) => 0.5 + (row % 5))];
        var plain = Validation.CrossValidate(plan, x, y, split, Metrics.LogLoss, options, Token);
        var weighted = Validation.CrossValidateWeighted(plan, x, y, weights, split, Metrics.LogLoss, options: options,
            cancellationToken: Token);
        int[] training = [.. Enumerable.Range(0, 160).Where(row => plain.FoldAssignments[row] != 0)];
        int[] heldOut = [.. Enumerable.Range(0, 160).Where(row => plain.FoldAssignments[row] == 0)];
        double[] labels = [.. training.Select(row => y[row])];
        AssertSameBits(plan.Fit(Rows(x, training), labels, options, Token).PredictProbabilities(Rows(x, heldOut)),
            [.. heldOut.Select(row => plain.Predictions[row])]);
        AssertSameBits(plan.FitWeighted(Rows(x, training), labels, [.. training.Select(row => weights[row])], options, Token)
            .PredictProbabilities(Rows(x, heldOut)), [.. heldOut.Select(row => weighted.Predictions[row])]);
    }

    [Fact]
    public void InvalidSettingsAreRejectedBeforeFitting()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TreeClassifiers.BoostedTrees(trees: 0));
        foreach (var invalid in new[] { 0, -0.5, 1.5, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => TreeClassifiers.BoostedTrees(learningRate: invalid));
            Assert.Throws<ArgumentOutOfRangeException>(() => TreeClassifiers.BoostedTrees(rowShare: invalid));
            Assert.Throws<ArgumentOutOfRangeException>(() => TreeClassifiers.BoostedTrees(columnShare: invalid));
        }

        foreach (var invalid in new[] { 0, -1, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => TreeClassifiers.BoostedTrees(positiveWeight: invalid));
        }

        Assert.Throws<OperationCanceledException>(() => TreeClassifiers.BoostedTrees().Fit(Column(1, 2), [0, 1],
            cancellationToken: new CancellationToken(true)));
    }

    // About a third of the labels are 1. The chance of one depends on the first two columns.
    internal static (Tensor<double> X, double[] Y) MakeLabels(int rows, int columns, int levels = 0)
    {
        var (x, targets) = MakeData(rows, columns, levels);
        var random = new Philox(451);
        return (x, [.. targets.Select(target => target + (3 * random.NextDouble()) > 5 ? 1.0 : 0)]);
    }

    internal static void AssertSameModel(BoostedTreesClassificationModel expected, BoostedTreesClassificationModel actual)
    {
        AssertSameBits([expected.StartingLogOdds], [actual.StartingLogOdds]);
        Assert.Equal(expected.Ensemble.Roots, actual.Ensemble.Roots);
        Assert.Equal(expected.Ensemble.Nodes, actual.Ensemble.Nodes);
        AssertSameBits(expected.TotalGains.ToArray(), actual.TotalGains.ToArray());
    }

    private static int CountEqualToFirst(double[] values) => values.TakeWhile(value => value == values[0]).Count();
}
