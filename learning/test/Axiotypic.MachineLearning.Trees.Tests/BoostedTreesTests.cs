// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;
using static Axiotypic.MachineLearning.SavedFiles;

namespace Axiotypic.MachineLearning.Trees;

public sealed class BoostedTreesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> Losses => ["squared", "huber", "absolute"];

    [Fact]
    public void TheLearningRateShrinksEachCorrection()
    {
        // The mean is 5. The first tree corrects 5 by half, and the second corrects 2.5 by half.
        var plan = TreeRegressors.BoostedTrees(trees: 2, learningRate: 0.5, tree: TreeRegressors.RegressionTree(maxLeaves: 2));
        var model = plan.Fit(Column(1, 2, 3, 4), [0, 0, 10, 10], cancellationToken: Token);
        Assert.Equal(2, model.TreeCount);
        Assert.Equal(5, model.StartingValue);
        Assert.Equal([1.25, 1.25, 8.75, 8.75], model.Predict(Column(1, 2, 3, 4)));

        // The gains are the decreases in the sum of squares, 4 × 5² and 4 × 2.5².
        Assert.Equal([125.0], model.TotalGains.ToArray());
        Assert.Equal([2], model.SplitCounts.ToArray());
        Assert.Null(model.EarlyStopping);
    }

    [Fact]
    public void TheHuberAndAbsoluteLossesLimitThePullOfAnExtremeTarget()
    {
        var x = Column(1, 2, 3, 4, 5, 6);
        double[] y = [0, 0, 0, 10, 10, 1e6];
        var tree = TreeRegressors.RegressionTree(maxLeaves: 2);

        // The median of the errors in each leaf is exact.
        var absolute = TreeRegressors.BoostedTrees(1, 1, RegressionLoss.Absolute, tree).Fit(x, y, cancellationToken: Token);
        Assert.Equal(5, absolute.StartingValue);
        Assert.Equal([0.0, 0, 0, 10, 10, 10], absolute.Predict(x));

        // Every error is clipped at 1, so no tree can move a prediction by more than that.
        var huber = TreeRegressors.BoostedTrees(1, 1, RegressionLoss.Huber(1), tree).Fit(x, y, cancellationToken: Token);
        Assert.All(huber.Predict(x), value => Assert.InRange(Math.Abs(value - huber.StartingValue), 1 - 1e-9, 1 + 1e-9));
    }

    [Fact]
    public void TheHuberLossAgreesWithTheSquaredLossBelowTheThreshold()
    {
        var (x, y) = MakeData(300, 4);
        var squared = TreeRegressors.BoostedTrees(30).Fit(x, y, cancellationToken: Token);
        var huber = TreeRegressors.BoostedTrees(30, loss: RegressionLoss.Huber(1e6)).Fit(x, y, cancellationToken: Token);
        AssertSameModel(squared, huber);
    }

    [Theory]
    [MemberData(nameof(Losses))]
    public void MoreTreesLowerTheTrainingLoss(string name)
    {
        var (x, y) = MakeData(300, 4);
        var loss = Loss(name);
        double[] ones = [.. y.Select(_ => 1.0)];
        double[] scores = [Score(1), Score(10), Score(100)];
        Assert.True(scores[1] < 0.8 * scores[0], $"{scores[0]} then {scores[1]}");
        Assert.True(scores[2] < 0.5 * scores[1], $"{scores[1]} then {scores[2]}");

        double Score(int trees) => loss.Score(y, TreeRegressors.BoostedTrees(trees, loss: loss)
            .Fit(x, y, cancellationToken: Token).Predict(x), ones);
    }

    [Fact]
    public void AThresholdUsesTheMedianDistanceOrReportsThatItCannot()
    {
        // The distances from the median, 3, are 2, 1, 0, 1 and 97.
        var usual = RegressionLoss.GetHuberThreshold([1, 2, 3, 4, 100]);
        Assert.Equal(1.994097, usual.Value, 12);
        Assert.False(usual.UsesMeanDeviation);

        // More than half are equal, so the median distance is 0. The mean distance is 2.5.
        var fallback = RegressionLoss.GetHuberThreshold([0, 0, 10, 0]);
        Assert.Equal(3.3625, fallback.Value, 12);
        Assert.True(fallback.UsesMeanDeviation);

        Assert.Throws<ArgumentException>(() => RegressionLoss.GetHuberThreshold([7, 7, 7]));
        Assert.Throws<ArgumentException>(() => RegressionLoss.GetHuberThreshold([]));
        Assert.Throws<ArgumentException>(() => RegressionLoss.GetHuberThreshold([1, double.NaN, 2]));
        Assert.Throws<OverflowException>(() =>
            RegressionLoss.GetHuberThreshold([-double.MaxValue, -double.MaxValue, double.MaxValue, double.MaxValue]));
    }

    [Theory]
    [InlineData("squared")]
    [InlineData("absolute")]
    public void AScoreOutsideTheDoubleRangeThrows(string name)
    {
        Assert.Throws<OverflowException>(() => Loss(name).Score([double.MaxValue], [double.MinValue], [1]));
    }

    [Fact]
    public void AFiniteHuberThresholdCanHaveADistanceOutsideTheDoubleRange()
    {
        // Only one of the three targets differs from the median, by twice the largest double.
        var threshold = RegressionLoss.GetHuberThreshold([double.MaxValue, double.MaxValue, double.MinValue]);
        Assert.True(threshold.UsesMeanDeviation);
        Assert.Equal(2 * 1.345 / 3, threshold.Value / double.MaxValue, 14);
    }

    [Fact]
    public void TheHuberThresholdCanBePositiveEvenWhenTheMeanDistanceRoundsToZero()
    {
        // The mean distance is 0.4 of the smallest double. Multiplying by 1.345 takes it above half.
        var threshold = RegressionLoss.GetHuberThreshold([0, 0, 0, 0, 2 * double.Epsilon]);
        Assert.True(threshold.UsesMeanDeviation);
        Assert.Equal(double.Epsilon, threshold.Value);
        Assert.Throws<OverflowException>(() => RegressionLoss.GetHuberThreshold([0, 0, double.Epsilon]));
    }

    [Fact]
    public void AFiniteHuberScoreCanHaveAnErrorOrLossOutsideTheDoubleRange()
    {
        // The difference is twice the largest double. The linear part of the loss takes a quarter of it.
        Assert.Equal(double.MaxValue / 2, RegressionLoss.Huber(0.25).Score([double.MaxValue], [double.MinValue], [1]));

        // Only the first row has an error. Its loss is 2^1199 and its share of the weight rounds to zero.
        var large = Math.ScaleB(1, 600);
        Assert.Equal(0.5, RegressionLoss.Huber(large).Score([large, 0], [0, 0], [1 / large, large]));
    }

    [Fact]
    public void EachLossScoresPredictionsInItsOwnWay()
    {
        double[] y = [0, 0, 0];
        double[] predictions = [1, -2, 5];
        double[] weights = [1, 1, 2];
        Assert.Equal(Math.Sqrt(55.0 / 4), RegressionLoss.Squared.Score(y, predictions, weights), 12);
        Assert.Equal(13.0 / 4, RegressionLoss.Absolute.Score(y, predictions, weights), 12);

        // With a threshold of 2 the losses are 0.5, 2 and 2 × (5 − 1) = 8.
        Assert.Equal(18.5 / 4, RegressionLoss.Huber(2).Score(y, predictions, weights), 12);
        Assert.Equal(2, RegressionLoss.Huber(2).Threshold);
        Assert.Null(RegressionLoss.Squared.Threshold);
        Assert.Null(RegressionLoss.Absolute.Threshold);

        // Each loss is 1.4e154² / 2. The sum of four is outside the range of a double, but their mean is not.
        Assert.Equal(9.8e307, RegressionLoss.Huber(1.4e154).Score([1.4e154, 1.4e154, 1.4e154, 1.4e154], [0, 0, 0, 0],
            [1, 1, 1, 1]), 1e295);

        // The loss of each row is near the smallest double. A mean of equal losses is that loss.
        double[] tiny = [.. Enumerable.Repeat(1e-161, 1000)];
        Assert.Equal(0.5 * 1e-161 * 1e-161, RegressionLoss.Huber(1).Score(tiny, new double[1000], [.. Enumerable.Repeat(1.0, 1000)]));
        Assert.Throws<ArgumentException>(() => RegressionLoss.Huber(2).Score(y, [1, 2], weights));
        Assert.Throws<ArgumentException>(() => RegressionLoss.Huber(2).Score(y, [1, 2, double.NaN], weights));
        Assert.Throws<ArgumentException>(() => RegressionLoss.Huber(2).Score(y, predictions, [0, 0, 0]));
        Assert.Throws<OverflowException>(() => RegressionLoss.Huber(1e200).Score(y, [0, 0, 1e180], weights));
    }

    [Theory]
    [MemberData(nameof(Losses))]
    public void ARowOfWeightZeroDoesNotAffectAScore(string name)
    {
        // The error of the second row is infinite in a double.
        var loss = Loss(name);
        Assert.Equal(loss.Score([0], [1], [1]), loss.Score([0, 1.7e308], [1, -1.7e308], [1, 0]));
    }

    [Theory]
    [MemberData(nameof(Losses))]
    public void AWeightActsAsCopiesOfARow(string name)
    {
        var (x, y) = MakeData(120, 3, levels: 12);
        double[] weights = [.. Enumerable.Range(0, 120).Select(row => (double)(row % 4))];
        int[] copies = [.. Enumerable.Range(0, 120).SelectMany(row => Enumerable.Repeat(row, row % 4))];
        var plan = TreeRegressors.BoostedTrees(20, 0.3, Loss(name),
            TreeRegressors.RegressionTree(maxLeaves: 6, minRowsPerLeaf: 7, minGain: 0.01, l1Penalty: 0.1, l2Penalty: 0.5));
        Assert.True(plan.AcceptsWeights);
        var weighted = plan.FitWeighted(x, y, weights, cancellationToken: Token);
        var repeated = plan.Fit(Rows(x, copies), [.. copies.Select(row => y[row])], cancellationToken: Token);
        Assert.Equal(repeated.SplitCounts.ToArray(), weighted.SplitCounts.ToArray());
        AssertClose(repeated.Predict(x), weighted.Predict(x), 1e-10);
        AssertClose(repeated.TotalGains.ToArray(), weighted.TotalGains.ToArray(), 1e-7);

        // A row with weight 0 can hold anything.
        var changed = (double[])y.Clone();
        changed[0] = 1e9;
        AssertSameModel(weighted, plan.FitWeighted(x, changed, weights, cancellationToken: Token));
    }

    [Fact]
    public void ASplitThatGainsNothingDoesNotCountWithWeightsEither()
    {
        // The first column separates three groups with targets far apart. In each group, both values of the second column have rows
        // with the same targets and weights, in another order. Weights such as 3.3 make every total inexact.
        var penalized = TreeRegressors.RegressionTree(l1Penalty: 0.1, l2Penalty: 1e-6);
        for (var seed = 0UL; seed < 200; seed++)
        {
            var random = new Philox(seed);
            var half = 2 + (int)(20 * random.NextDouble());
            var (x, y, weights) = (new List<double>(), new List<double>(), new List<double>());
            for (var group = 0; group < 3; group++)
            {
                (double Target, double Weight)[] rows = [.. Enumerable.Range(0, half).Select(row =>
                    (row == 0 ? 0 : Math.Floor(3 * random.NextDouble()), 1.1 * (1 + Math.Floor(9 * random.NextDouble()))))];
                for (var side = 0; side < 2; side++)
                {
                    foreach (var (target, weight) in side == 0 ? rows : [.. rows.Reverse()])
                    {
                        x.AddRange([group, side]);
                        y.Add((1e6 * group * group) + target);
                        weights.Add(weight);
                    }
                }
            }

            var features = Tensor.Create<double>([.. x], [y.Count, 2]);
            foreach (var tree in new[] { TreeRegressors.RegressionTree(), penalized })
            {
                var plan = TreeRegressors.BoostedTrees(1, 1, tree: tree);
                Assert.Equal([2, 0], plan.Fit(features, [.. y], cancellationToken: Token).SplitCounts.ToArray());
                Assert.Equal([2, 0], plan.FitWeighted(features, [.. y], [.. weights], cancellationToken: Token).SplitCounts.ToArray());
            }
        }
    }

    [Fact]
    public void APenaltyDoesNotLetASplitThatGainsNothingCount()
    {
        // Both values of the feature have the same mean. The errors on each side then add up to zero, except for rounding.
        var plan = TreeRegressors.BoostedTrees(1, 1, tree: TreeRegressors.RegressionTree(l2Penalty: 1));
        for (var size = 3; size <= 12; size++)
        {
            for (var ones = 1; ones < size; ones++)
            {
                var x = Column([.. Enumerable.Range(0, 3 * size).Select(row => row < size ? 0.0 : 1)]);
                double[] y = [.. Enumerable.Range(0, 3 * size).Select(row => row % size < ones ? 1.0 : 0)];
                Assert.Equal(0, plan.Fit(x, y, cancellationToken: Token).SplitCounts[0]);
            }
        }
    }

    [Fact]
    public void ALightRowStillGetsALeafOfItsOwn()
    {
        // The last row has so little weight that its split gains far less than rounding could move the errors of the other two.
        var tree = TreeRegressors.RegressionTree(maxLeaves: 2);
        var model = TreeRegressors.BoostedTrees(1, 1, tree: tree).FitWeighted(Column(1, 1, 2), [0, 10, 20], [1e20, 1e20, 1],
            cancellationToken: Token);
        AssertClose([5, 5, 20], model.Predict(Column(1, 1, 2)), 1e-12);
    }

    [Theory]
    [InlineData(1e300)]
    [InlineData(1e-300)]
    public void VeryLargeAndSmallWeightsStayInRange(double size)
    {
        // The limit on rows is a total weight, so the small weights leave no room for a split.
        var plan = TreeRegressors.BoostedTrees(1, 1, tree: TreeRegressors.RegressionTree(maxLeaves: 2));
        var model = plan.FitWeighted(Column(1, 2, 3, 4), [0, 0, 10, 10], [size, size, size, 3 * size], cancellationToken: Token);
        if (size > 1)
        {
            AssertClose([0, 0, 10, 10], model.Predict(Column(1, 2, 3, 4)), 1e-12);
        }
        else
        {
            AssertClose([20.0 / 3], model.Predict(Column(1)), 1e-12);
        }
    }

    [Theory]
    [InlineData(60)]
    [InlineData(1023)]
    public void AUnitWeightStillMakesALeafBesideAMuchLargerWeight(int power)
    {
        // Adding 1 to the larger weight rounds back to that weight. Both children still meet the minimum.
        double[] weights = [Math.ScaleB(1, power), 1];
        foreach (var x in new[] { Column(1, 2), Column(2, 1), Column(1, double.NaN) })
        {
            var model = TreeRegressors.BoostedTrees(1, 1).FitWeighted(x, [0, 1], weights, cancellationToken: Token);
            Assert.Equal([0.0, 1], model.Predict(x));
            Assert.Equal(1, model.TotalGains[0]);
        }
    }

    [Fact]
    public void RoundingInTheWeightsDoesNotTakeARowFromALeaf()
    {
        // Ten times 0.1 adds up to a little less than 1.
        double[] x = [.. Enumerable.Range(0, 20)];
        double[] y = [.. x.Select(value => value < 10 ? 0.0 : 1)];
        double[] weights = [.. x.Select(_ => 0.1)];
        var model = TreeRegressors.BoostedTrees(1, 1).FitWeighted(Column(x), y, weights, cancellationToken: Token);
        AssertClose(y, model.Predict(Column(x)), 1e-12);
    }

    [Theory]
    [MemberData(nameof(Losses))]
    public void AnyNumberOfWorkersGivesTheSameModel(string name)
    {
        var (x, y) = MakeData(8192, 9);
        double[] weights = [.. y.Select((_, row) => 1 + (row % 3 * 0.5))];
        var plan = TreeRegressors.BoostedTrees(6, 0.2, Loss(name), TreeRegressors.RegressionTree(minRowsPerLeaf: 20),
            rowShare: 0.7, columnShare: 0.6);
        var one = Fit(1, 42);
        AssertSameModel(one, Fit(8, 42));
        Assert.False(one.Nodes.SequenceEqual(Fit(1, 43).Nodes));

        BoostedTreesRegressionModel Fit(int workers, ulong seed) => plan.FitWeighted(x, y, weights,
            new FitOptions { MaxDegreeOfParallelism = workers, Seed = seed }, Token);
    }

    [Fact]
    public void EachTreeDrawsItsOwnRowsFromAPermanentStream()
    {
        // A tree with one leaf moves the prediction to the mean of its rows. The targets are powers of two, so four times that
        // mean shows which four of the eight rows it drew.
        const int Rows = 8;
        const int Trees = 4000;
        double[] y = [.. Enumerable.Range(0, Rows).Select(row => Math.ScaleB(1, row))];
        var plan = TreeRegressors.BoostedTrees(Trees, 1, tree: TreeRegressors.RegressionTree(maxLeaves: 1), rowShare: 0.5);
        var model = plan.Fit(Column(y), y, new FitOptions { Seed = 9 }, Token);
        var prediction = model.StartingValue;
        var counts = new int[Rows];
        for (var tree = 0; tree < Trees; tree++)
        {
            prediction += model.Nodes[model.Roots[tree]].Number;
            var rows = (int)Math.Round(4 * prediction);
            Assert.Equal(4 * prediction, rows, 1e-6);
            Assert.Equal(4, int.PopCount(rows));
            for (var row = 0; row < Rows; row++)
            {
                counts[row] += (rows >> row) & 1;
            }

            // The rule for selecting rows is part of what a seed means.
            var random = PhiloxStreams.Create(9, (RandomStreamOperation)257, job: tree);
            var expected = 0;
            for (var row = 0; row < Rows; row++)
            {
                expected |= random.NextDouble() * (Rows - row) < 4 - int.PopCount(expected) ? 1 << row : 0;
            }

            Assert.Equal(expected, rows);
        }

        // Each count has mean 2,000 and standard deviation 32.
        Assert.All(counts, count => Assert.InRange(count, 1840, 2160));
    }

    [Fact]
    public void WeightsThatAddUpToOneAllowNoSplit()
    {
        // A leaf needs a total weight of 1, so two leaves need 2. The documentation tells callers to divide by the mean.
        const int Rows = 64;
        var (x, y) = MakeData(Rows, 2);
        var plan = TreeRegressors.BoostedTrees(5);
        var options = new FitOptions { Seed = 3 };
        double[] weights = [.. Enumerable.Repeat(1.0 / Rows, Rows)];
        Assert.Equal([0, 0], plan.FitWeighted(x, y, weights, options, Token).SplitCounts.ToArray());
        var mean = weights.Average();
        AssertSameModel(plan.Fit(x, y, options, Token),
            plan.FitWeighted(x, y, [.. weights.Select(weight => weight / mean)], options, Token));
    }

    [Fact]
    public void ATreeCanDrawOnlyRowsWithTinyWeights()
    {
        // Beside the weight of the first row, the others are 0 in a double. Each tree has one leaf, which moves the prediction
        // to the weighted mean of the four rows that the tree drew. That is 1, the first target, if it drew the first row.
        // Otherwise the weights are equal, and four times the mean is the sum of four other powers of two.
        const int Trees = 40;
        double[] y = [.. Enumerable.Range(0, 8).Select(row => Math.ScaleB(1, row))];
        double[] weights = [1e300, .. Enumerable.Repeat(1e-300, 7)];
        var model = TreeRegressors.BoostedTrees(Trees, 1, tree: TreeRegressors.RegressionTree(maxLeaves: 1), rowShare: 0.5)
            .FitWeighted(Column(y), y, weights, new FitOptions { Seed = 9 }, Token);
        var (prediction, without) = (model.StartingValue, 0);
        for (var tree = 0; tree < Trees; tree++)
        {
            prediction += model.Nodes[model.Roots[tree]].Number;
            var random = PhiloxStreams.Create(9, (RandomStreamOperation)257, job: tree);
            var drawn = 0;
            for (var row = 0; row < 8; row++)
            {
                drawn |= random.NextDouble() * (8 - row) < 4 - int.PopCount(drawn) ? 1 << row : 0;
            }

            var hasFirst = (drawn & 1) != 0;
            without += hasFirst ? 0 : 1;
            Assert.Equal(hasFirst ? 1 : drawn / 4.0, prediction, 1e-9);
        }

        Assert.InRange(without, 1, Trees - 1);
    }

    [Fact]
    public void ARowThatATreeDidNotDrawDoesNotSetTheScaleOfItsTargets()
    {
        // Beside the target of row 5, the squares of the others are 0 in a double. Its weight is too small to move the
        // starting value far. A tree that did not draw it must still separate the targets of 0 from those of 1.
        const int Rows = 40;
        double[] y = [.. Enumerable.Range(0, Rows).Select(row => row < Rows / 2 ? 0.0 : 1)];
        double[] weights = [.. Enumerable.Repeat(1.0, Rows)];
        (y[5], weights[5]) = (1e200, 1e-200);
        var plan = TreeRegressors.BoostedTrees(1, 1, tree: TreeRegressors.RegressionTree(maxLeaves: 2), rowShare: 0.5);
        var x = Column([.. Enumerable.Range(0, Rows).Select(row => (double)row)]);
        var without = 0;
        for (var seed = 0UL; seed < 20; seed++)
        {
            var random = PhiloxStreams.Create(seed, (RandomStreamOperation)257, job: 0);
            var (drawn, hasFar) = (0, false);
            for (var row = 0; row < Rows; row++)
            {
                if (random.NextDouble() * (Rows - row) < (Rows / 2) - drawn)
                {
                    drawn++;
                    hasFar |= row == 5;
                }
            }

            if (!hasFar)
            {
                without++;
                Assert.Equal(3, plan.FitWeighted(x, y, weights, new FitOptions { Seed = seed }, Token).Nodes.Length);
            }
        }

        Assert.InRange(without, 1, 19);
    }

    [Fact]
    public void EachTreeSplitsOnlyOnItsShareOfTheColumns()
    {
        var (x, y) = MakeData(200, 6);
        var plan = TreeRegressors.BoostedTrees(40, tree: TreeRegressors.RegressionTree(minRowsPerLeaf: 5), columnShare: 0.34);
        var model = plan.Fit(x, y, new FitOptions { Seed = 3 }, Token);
        var used = new HashSet<string>();
        for (var tree = 0; tree < model.TreeCount; tree++)
        {
            var random = PhiloxStreams.Create(3, (RandomStreamOperation)258, job: tree);
            var allowed = new List<int>();
            for (var column = 0; column < 6; column++)
            {
                if (random.NextDouble() * (6 - column) < 2 - allowed.Count)
                {
                    allowed.Add(column);
                }
            }

            var end = tree + 1 < model.TreeCount ? model.Roots[tree + 1] : model.Nodes.Length;
            foreach (var node in model.Nodes[model.Roots[tree]..end])
            {
                Assert.True(node.Left == 0 || allowed.Contains(node.Column));
            }

            used.Add(string.Join(',', allowed));
        }

        Assert.True(used.Count > 5);
        Assert.All(model.SplitCounts.ToArray(), count => Assert.True(count > 0));
    }

    [Fact]
    public void ARowThatATreeDidNotDrawStillMovesWithThatTree()
    {
        // If its prediction did not move, the next tree would correct the same error again.
        var (x, y) = MakeData(100, 2);
        var plan = TreeRegressors.BoostedTrees(200, 0.3, tree: TreeRegressors.RegressionTree(maxLeaves: 4), rowShare: 0.3);
        var model = plan.Fit(x, y, new FitOptions { Seed = 1 }, Token);
        var error = Metrics.RootMeanSquaredError(y, model.Predict(x));
        Assert.True(error < 0.35, $"The error is {error}.");
    }

    [Fact]
    public void MissingValuesFollowTheSideThatLowersTheLoss()
    {
        var x = Column(1, 2, 3, 4, double.NaN, double.NaN);
        var plan = TreeRegressors.BoostedTrees(1, 1, RegressionLoss.Absolute, TreeRegressors.RegressionTree(maxLeaves: 2));
        var model = plan.Fit(x, [0, 0, 10, 10, 10, 10], cancellationToken: Token);
        Assert.True(plan.AcceptsMissingFeatures);
        Assert.True(model.AcceptsMissingFeatures);
        Assert.Equal([0.0, 10, 10], model.Predict(Column(1, 4, double.NaN)));
        Assert.Throws<ArgumentException>(() => model.Predict(Column(double.PositiveInfinity)));
        Assert.Throws<ArgumentException>(() => plan.Fit(Column(1, double.NegativeInfinity), [1, 2], cancellationToken: Token));
    }

    [Fact]
    public void ImportanceCountsOnlyTheColumnsThatSplit()
    {
        var x = Tensor.Create<double>([7, 1, 1, 7, 2, 1, 7, 3, 1, 7, 4, 2], [4, 3]);
        var model = TreeRegressors.BoostedTrees(1, 1).Fit(x, [0, 0, 10, 14], cancellationToken: Token);

        // Splits on column 1 at 2.5, then on the same column at 3.5. Column 2 gives the second gain too, but comes later.
        // The sums of squares fall from 152 to 8, and then to 0.
        Assert.Equal([0, 2, 0], model.SplitCounts.ToArray());
        AssertClose([0, 152, 0], model.TotalGains.ToArray(), 1e-12);
    }

    [Theory]
    [InlineData(900)]
    [InlineData(-900)]
    public void TheUnitsOfTheTargetsDoNotChangeTheFit(int exponent)
    {
        var (x, y) = MakeData(200, 3);
        foreach (var threshold in new double?[] { null, 0.5 })
        {
            var small = Fit(y, threshold);
            var scaled = Fit([.. y.Select(value => Math.ScaleB(value, exponent))],
                threshold is { } value ? Math.ScaleB(value, exponent) : null);
            Assert.Equal(small.SplitCounts.ToArray(), scaled.SplitCounts.ToArray());
            AssertClose(small.Predict(x), [.. scaled.Predict(x).Select(value => Math.ScaleB(value, -exponent))], 1e-12);
        }

        BoostedTreesRegressionModel Fit(double[] targets, double? threshold) => TreeRegressors.BoostedTrees(20,
            loss: threshold is { } value ? RegressionLoss.Huber(value) : RegressionLoss.Squared).Fit(x, targets,
            cancellationToken: Token);
    }

    [Fact]
    public void TargetsWithoutARepresentableDifferenceAreRefused()
    {
        double[] y = [-double.MaxValue, -double.MaxValue, -double.MaxValue, double.MaxValue];
        Assert.Throws<OverflowException>(() => TreeRegressors.BoostedTrees(loss: RegressionLoss.Absolute)
            .Fit(Column(1, 2, 3, 4), y, cancellationToken: Token));
    }

    [Fact]
    public void ConstantFeaturesAndTargetsGiveTheStartingValue()
    {
        var constant = TreeRegressors.BoostedTrees(5).Fit(Column(1, 2, 3), [0.1, 0.1, 0.1], cancellationToken: Token);
        Assert.Equal([0.1], constant.Predict(Column(9)));
        var model = TreeRegressors.BoostedTrees(5).Fit(Column(1, 1, double.NaN, double.NaN), [1, 3, 1, 3],
            cancellationToken: Token);
        Assert.Equal([2.0], model.Predict(Column(9)));
        Assert.Equal([0], model.SplitCounts.ToArray());
    }

    [Fact]
    public void PredictionReadsStridedRowsAndDoesNotAllocate()
    {
        double[] data = [7, 1, double.PositiveInfinity, 7, 2, 0, 7, 3, 0, 7, 4, 0];
        var x = new ReadOnlyTensorSpan<double>(data, [4, 2], [3, 1]);
        var model = TreeRegressors.BoostedTrees(1, 1).FitSpan(x, [0, 0, 10, 10], cancellationToken: Token);
        var output = new double[4];
        model.PredictInto(x, output);
        Assert.Equal([0.0, 0, 10, 10], output);
        var allocated = AllocationCounter.Allocated(() =>
        {
            model.PredictInto(new ReadOnlyTensorSpan<double>(data, [4, 2], [3, 1]), output);
            return output;
        });
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void CrossValidationFitsEachFoldAloneAndPassesOnTheWeights()
    {
        var (x, y) = MakeData(120, 3);
        var plan = TreeRegressors.BoostedTrees(20, rowShare: 0.8, tree: TreeRegressors.RegressionTree(minRowsPerLeaf: 5));
        var options = new FitOptions { Seed = 4, MaxDegreeOfParallelism = 3 };
        var split = Splits.GroupKFold(4, [.. Enumerable.Range(0, 120).Select(row => row / 4)]);
        double[] weights = [.. y.Select((_, row) => row % 5 * 0.5)];
        var plain = Validation.CrossValidate(plan, x, y, split, Metrics.MeanAbsoluteError, options, Token);
        var weighted = Validation.CrossValidateWeighted(plan, x, y, weights, split, Metrics.MeanAbsoluteError, options: options,
            cancellationToken: Token);
        int[] training = [.. Enumerable.Range(0, 120).Where(row => plain.FoldAssignments[row] != 0)];
        int[] heldOut = [.. Enumerable.Range(0, 120).Where(row => plain.FoldAssignments[row] == 0)];
        double[] trainingTargets = [.. training.Select(row => y[row])];
        AssertSameBits(plan.Fit(Rows(x, training), trainingTargets, options, Token).Predict(Rows(x, heldOut)),
            [.. heldOut.Select(row => plain.Predictions[row])]);
        AssertSameBits(plan.FitWeighted(Rows(x, training), trainingTargets, [.. training.Select(row => weights[row])], options,
            Token).Predict(Rows(x, heldOut)), [.. heldOut.Select(row => weighted.Predictions[row])]);
        Assert.NotEqual(plain.PooledScore, weighted.PooledScore);
    }

    [Fact]
    public void InvalidSettingsAreRejectedBeforeFitting()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TreeRegressors.BoostedTrees(trees: 0));
        foreach (var invalid in new[] { 0, -0.5, 1.5, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => TreeRegressors.BoostedTrees(learningRate: invalid));
            Assert.Throws<ArgumentOutOfRangeException>(() => TreeRegressors.BoostedTrees(rowShare: invalid));
            Assert.Throws<ArgumentOutOfRangeException>(() => TreeRegressors.BoostedTrees(columnShare: invalid));
        }

        foreach (var invalid in new[] { 0, -1, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => RegressionLoss.Huber(invalid));
        }

        Assert.Throws<OperationCanceledException>(() => TreeRegressors.BoostedTrees().Fit(Column(1, 2), [1, 2],
            cancellationToken: new CancellationToken(true)));
    }

    internal static RegressionLoss Loss(string name) => name switch
    {
        "squared" => RegressionLoss.Squared,
        "absolute" => RegressionLoss.Absolute,
        _ => RegressionLoss.Huber(0.5),
    };

    internal static Tensor<double> Column(params double[] values) => Tensor.Create(values, [values.Length, 1]);

    internal static Tensor<double> Rows(Tensor<double> x, int[] rows)
    {
        var columns = (int)x.Lengths[1];
        return Tensor.Create([.. rows.SelectMany(row => Enumerable.Range(0, columns).Select(column => x[row, column]))],
            [rows.Length, columns]);
    }

    // The target depends on the first two columns. One value in 10 of every column is missing.
    internal static (Tensor<double> X, double[] Y) MakeData(int rows, int columns, int levels = 0)
    {
        var random = new Philox(450);
        var data = new double[rows * columns];
        var y = new double[rows];
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < columns; column++)
            {
                var value = random.NextDouble();
                data[(row * columns) + column] = levels == 0 ? value : Math.Floor(value * levels);
            }

            var (first, second) = (data[row * columns], data[(row * columns) + 1]);
            var unit = Math.Max(levels, 1);
            y[row] = (3 * first / unit) + (second > 0.4 * unit ? 2 : 0) + (0.3 * random.NextDouble());
            for (var column = 0; column < columns; column++)
            {
                if (random.NextDouble() < 0.1)
                {
                    data[(row * columns) + column] = double.NaN;
                }
            }
        }

        return (Tensor.Create(data, [rows, columns]), y);
    }

    internal static void AssertSameModel(BoostedTreesRegressionModel expected, BoostedTreesRegressionModel actual)
    {
        AssertSameBits([expected.StartingValue], [actual.StartingValue]);
        Assert.Equal(expected.Roots, actual.Roots);
        Assert.Equal(expected.Nodes, actual.Nodes);
        AssertSameBits([.. expected.Nodes.ToArray().Select(node => node.Number)],
            [.. actual.Nodes.ToArray().Select(node => node.Number)]);
        AssertSameBits(expected.TotalGains.ToArray(), actual.TotalGains.ToArray());
    }

    internal static void AssertClose(double[] expected, double[] actual, double tolerance)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], tolerance);
        }
    }
}
