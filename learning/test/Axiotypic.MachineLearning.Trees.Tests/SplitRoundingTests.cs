// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;
using static Axiotypic.MachineLearning.Trees.BoostedTreesTests;

namespace Axiotypic.MachineLearning.Trees;

// Rounding must not decide between equal gains, make a gain out of nothing or hide a real one.
public sealed class SplitRoundingTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(1, 0, 0)]
    public void TheFirstOfTwoMirroredColumnsWins(double first, double second, double third)
    {
        // The columns are 0, 1, 2 and 2, 1, 0. Both separate the first row or the last one, but they send (0, 0) to different sides.
        var x = Tensor.Create<double>([0, 2, 1, 1, 2, 0], [3, 2]);
        var row = Tensor.Create<double>([0, 0], [1, 2]);
        var model = TreeRegressors.RegressionTree(maxLeaves: 2).Fit(x, [first, second, third], cancellationToken: Token);
        Assert.Equal(first, model.Predict(row)[0], 1e-15);
    }

    // The last two columns mirror the first two, so every split on them has an equal one on an earlier column.
    [Theory]
    [InlineData(0, 0)]
    [InlineData(0.3, 0.7)]
    public void NoTreeSplitsOnAMirroredColumn(double l1Penalty, double l2Penalty)
    {
        var splits = 0;
        var tree = TreeRegressors.RegressionTree(maxLeaves: 8, l1Penalty: l1Penalty, l2Penalty: l2Penalty);
        for (var seed = 0UL; seed < 100; seed++)
        {
            var random = new Philox(seed);
            var (x, y) = MakeMirrored(ref random, 60, levels: 5);
            double[] weights = [.. y.Select(_ => 0.1 * (1 + Math.Floor(20 * random.NextDouble())))];
            double[] labels = [0, 1, .. y[2..].Select(value => value > 2 ? 1.0 : 0)];
            var model = tree.Fit(x, y, cancellationToken: Token);
            splits += model.LeafCount - 1;
            Assert.All(model.Nodes.ToArray(), node => Assert.InRange(node.Column, 0, 1));
            foreach (var loss in new[] { "squared", "absolute", "huber" })
            {
                var plan = TreeRegressors.BoostedTrees(1, 1, Loss(loss), tree);
                Assert.Equal([0, 0], plan.Fit(x, y, cancellationToken: Token).SplitCounts[2..]);
                Assert.Equal([0, 0], plan.FitWeighted(x, y, weights, cancellationToken: Token).SplitCounts[2..]);
            }

            var classifier = TreeClassifiers.BoostedTrees(3, 0.5, tree: tree);
            Assert.Equal([0, 0], classifier.Fit(x, labels, cancellationToken: Token).SplitCounts[2..]);
            Assert.Equal([0, 0], classifier.FitWeighted(x, labels, weights, cancellationToken: Token).SplitCounts[2..]);
        }

        // Penalties can make every split a loss, but seldom do here.
        Assert.True(splits > 200);
    }

    [Fact]
    public void TheLowestOfTwoEqualCutsWins()
    {
        // The targets read the same in both directions, so each cut has an equal one in the other half.
        for (var seed = 0UL; seed < 200; seed++)
        {
            var random = new Philox(seed);
            double[] half = [.. Enumerable.Range(0, 5).Select(_ => Math.Floor(4 * random.NextDouble()))];
            double[] y = [7, .. half, .. half.Reverse(), 7];
            var model = TreeRegressors.RegressionTree(maxLeaves: 2).Fit(Column([.. Enumerable.Range(0, 12)]), y,
                cancellationToken: Token);
            Assert.InRange(model.Nodes[0].Threshold, 0, 5.5);
        }
    }

    [Fact]
    public void TheFirstOfTwoEqualLeavesUsesTheLastOfTheBudget()
    {
        // The first column separates two copies of the same targets, 100 apart. Then both leaves have the same best split.
        for (var seed = 0UL; seed < 200; seed++)
        {
            var random = new Philox(seed);
            double[] targets = [0, 1, .. Enumerable.Range(0, 5).Select(_ => Math.Floor(4 * random.NextDouble()))];
            double[] y = [.. targets, .. targets.Select(value => value + 100)];
            var x = Tensor.Create([.. Enumerable.Range(0, 14).SelectMany(row => new double[] { row / 7, row % 7 })], [14, 2]);
            var model = TreeRegressors.RegressionTree(maxLeaves: 3).Fit(x, y, cancellationToken: Token);
            Assert.Equal(3, model.LeafCount);
            Assert.Equal(0, model.Nodes[0].Column);
            Assert.NotEqual(0, model.Nodes[1].Left);
            Assert.Equal(0, model.Nodes[2].Left);
        }
    }

    [Theory]
    [InlineData("tree", false)]
    [InlineData("tree", true)]
    [InlineData("boosted trees", false)]
    [InlineData("boosted trees", true)]
    [InlineData("classifier", false)]
    [InlineData("classifier", true)]
    public void ASplitBetweenEqualMeansGainsNothing(string model, bool missing)
    {
        // Both values of the only column have the same share of positive rows. One of them can be a missing value.
        var tree = TreeRegressors.RegressionTree(maxLeaves: 2);
        var categories = TreeRegressors.RegressionTree(maxLeaves: 2, categories: new CategoryColumns([0], minRows: 1, shrinkage: 0));
        for (var size = 2; size <= 10; size++)
        {
            for (var positives = 1; positives < size; positives++)
            {
                for (var copies = 0; copies < 9; copies++)
                {
                    var (left, right) = (size * (1 + (copies % 3)), size * (1 + (copies / 3)));
                    int[] rows = [.. Enumerable.Range(0, left + right)];
                    double[] y = [.. rows.Select(row => row % size < positives ? 1.0 : 0)];
                    double[] weights = [.. rows.Select(row => 1 + (0.1 * (row % size)))];
                    var x = Column([.. rows.Select(row => row < left ? 0 : missing ? double.NaN : 1)]);
                    foreach (var plan in new[] { tree, categories })
                    {
                        var boosted = TreeRegressors.BoostedTrees(3, 0.5, tree: plan);
                        var classifier = TreeClassifiers.BoostedTrees(3, 0.5, tree: plan);
                        int[] splits = model switch
                        {
                            "tree" => [plan.Fit(x, y, cancellationToken: Token).LeafCount - 1],
                            "classifier" => [classifier.Fit(x, y, cancellationToken: Token).SplitCounts[0],
                                classifier.FitWeighted(x, y, weights, cancellationToken: Token).SplitCounts[0]],
                            _ => [boosted.Fit(x, y, cancellationToken: Token).SplitCounts[0],
                                boosted.FitWeighted(x, y, weights, cancellationToken: Token).SplitCounts[0]],
                        };
                        Assert.All(splits, count => Assert.Equal(0, count));
                    }
                }
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1e6)]
    [InlineData(1e9)]
    public void ANodeFarFromZeroGainsNothingFromEqualMeans(double offset)
    {
        // The first column separates the offset from 0. The second repeats the same targets and weights on both of its sides.
        for (var seed = 0UL; seed < 50; seed++)
        {
            var random = new Philox(seed);
            double[] targets = [.. Enumerable.Range(0, 7).Select(_ => Math.Floor(4 * random.NextDouble()) / 30)];
            double[] weights = [.. targets.Select(_ => 1 + (0.1 * Math.Floor(9 * random.NextDouble())))];
            int[] rows = [.. Enumerable.Range(0, 42)];
            var x = Tensor.Create([.. rows.SelectMany(row => new double[] { row / 21, row % 21 < 7 ? 0 : 1 })], [42, 2]);
            double[] y = [.. rows.Select(row => (row / 21 * offset) + targets[row % 7])];
            Assert.Equal(2, TreeRegressors.RegressionTree().Fit(x, y, cancellationToken: Token).LeafCount);
            Assert.Equal([1, 0], TreeRegressors.BoostedTrees(1, 1).FitWeighted(x, y, [.. rows.Select(row => weights[row % 7])],
                cancellationToken: Token).SplitCounts);
        }
    }

    [Theory]
    [InlineData(1e-150)]
    [InlineData(1e-20)]
    [InlineData(1)]
    [InlineData(1e20)]
    [InlineData(1e150)]
    public void ASmallLimitKeepsARealGain(double size)
    {
        // The targets are ±size, and those of the second value are higher by a millionth. Each side has 20 rows, so the split
        // gains 20 × 20 / 40 times the square of the difference.
        double[] x = [.. Enumerable.Range(0, 40).Select(row => (double)(row / 20))];
        double[] y = [.. Enumerable.Range(0, 40).Select(row => size * ((row % 2 == 0 ? 1 : -1) + (1e-6 * (row / 20))))];
        var gain = 10 * (size * 1e-6) * (size * 1e-6);
        Assert.Equal(2, Leaves(0));
        Assert.Equal(2, Leaves(double.Epsilon));
        Assert.Equal(2, Leaves(0.999 * gain));
        Assert.Equal(1, Leaves(1.001 * gain));

        int Leaves(double minGain) => TreeRegressors.RegressionTree(minGain: minGain, maxLeaves: 2)
            .Fit(Column(x), y, cancellationToken: Token).LeafCount;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ALightRowStillGainsBesideHeavyOnes(double side)
    {
        // The heavy rows cannot be separated. The rounding error of their sum is larger than the target of the light row.
        double[] weights = [1e25, 1e25, 1e25, 1e25, 1];
        foreach (var categories in new[] { null, new CategoryColumns([0], minRows: 1, shrinkage: 0) })
        {
            var tree = TreeRegressors.RegressionTree(maxLeaves: 2, categories: categories);
            var model = TreeRegressors.BoostedTrees(1, 1, tree: tree).FitWeighted(Column(side, side, side, side, 1 - side),
                [0, 1, 0, 1, 100], weights, cancellationToken: Token);
            AssertClose([0.5, 100], model.Predict(Column(side, 1 - side)), 1e-12);
        }
    }

    [Fact]
    public void AnyNumberOfWorkersBreaksTiesInTheSameWay()
    {
        // Four columns of this length are enough for the search to use the workers.
        var random = new Philox(1779);
        var (x, y) = MakeMirrored(ref random, 9_000, levels: 6);
        double[] labels = [.. y.Select(value => value > 2 ? 1.0 : 0)];
        var tree = TreeRegressors.RegressionTree(maxLeaves: 40);
        var classifier = TreeClassifiers.BoostedTrees(4, 0.5, tree: tree);
        var (one, eight) = (new FitOptions { MaxDegreeOfParallelism = 1 }, new FitOptions { MaxDegreeOfParallelism = 8 });
        var nodes = tree.Fit(x, y, one, Token).Nodes.ToArray();
        Assert.Equal(nodes, tree.Fit(x, y, eight, Token).Nodes.ToArray());
        Assert.All(nodes, node => Assert.InRange(node.Column, 0, 1));
        var model = classifier.Fit(x, labels, one, Token);
        BoostedTreesClassifierTests.AssertSameModel(model, classifier.Fit(x, labels, eight, Token));
        Assert.Equal([0, 0], model.SplitCounts[2..]);
    }

    // Two columns of whole numbers and their mirror images, with whole numbers from 0 to 5 as targets.
    private static (Tensor<double> X, double[] Y) MakeMirrored(ref Philox random, int rows, int levels)
    {
        var x = new double[rows * 4];
        var y = new double[rows];
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < 2; column++)
            {
                var value = Math.Floor(levels * random.NextDouble());
                x[(row * 4) + column] = value;
                x[(row * 4) + column + 2] = levels - 1 - value;
            }

            y[row] = Math.Floor(6 * random.NextDouble());
        }

        return (Tensor.Create(x, [rows, 4]), y);
    }
}
