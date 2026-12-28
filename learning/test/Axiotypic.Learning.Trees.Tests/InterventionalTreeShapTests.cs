// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Learning.Explainability;

namespace Axiotypic.Learning.Trees;

public sealed class InterventionalTreeShapTests
{
    private const double Tolerance = 1e-11;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AConstantTreeGivesEveryInputZero()
    {
        var x = Tensor.Create<double>([1, 2, 3, 4], [2, 2]);
        var model = TreeRegressors.RegressionTree().Fit(x, [7, 7], cancellationToken: Token);
        Assert.Equal(1, model.LeafCount);
        var result = Check(model, x, x);
        Assert.Equal(7, result.BaseValue);
        Assert.Equal([0.0, 0, 0, 0], result.Values);
        Assert.Equal(4, result.NodeVisits);
    }

    [Fact]
    public void RepeatedCutsUseTheSameSourceEvenWhenTheMissingDirectionsDiffer()
    {
        // Column 0 chooses the left subtree at zero. There, the same column splits at -2.
        var model = new RegressionTreeModel(2,
        [
            new(8, 0, Left: 1, Column: 0, Threshold: 0, MissingLeft: true),
            new(4, 0, Left: 3, Column: 0, Threshold: -2, MissingLeft: false),
            new(4, 0, Left: 5, Column: 1, Threshold: 2, MissingLeft: true),
            new(2, 1), new(2, 3), new(2, 6), new(2, 10),
        ]);
        var reference = Tensor.Create<double>([-3, 0], [1, 2]);
        var rows = Tensor.Create<double>([2, 4, double.NaN, 0, 2, double.NaN, -2, 4, 0, 2], [5, 2]);
        var result = Check(model, reference, rows);
        Assert.Equal([10.0, 3, 6, 1, 3], result.Predictions);

        // For (2, 4) one order moves from 1 to 6 to 10. The other moves from 1 to 1 to 10.
        Assert.Equal(1, result.BaseValue);
        Assert.Equal(7, result.Values[0], Tolerance);
        Assert.Equal(2, result.Values[1], Tolerance);
        Check(model, rows, reference);
    }

    [Fact]
    public void AVersionOneFileNeedsOnlyItsExistingSplitsAndLeafValues()
    {
        var model = SavedBoostedTreesTests.LoadVersionOne();
        Assert.Equal(5, model.StartingValue);
        var reference = Tensor.Create<double>([1, double.NaN, -1, 3], [2, 2]);
        var rows = Tensor.Create<double>([0.5, 3, double.NaN, 2.5, -1, double.NaN], [3, 2]);
        var result = Check(model, reference, rows);
        Assert.Equal(3.25, result.BaseValue, Tolerance);
        Assert.Equal([7.25, 0.25, 0.25], result.Predictions);
    }

    [Fact]
    public void FittedSingleAndBoostedTreesMatchEnumerationBeforeAndAfterReload()
    {
        var (x, y) = BoostedTreesTests.MakeData(256, 5);
        var (reference, _) = BoostedTreesTests.MakeData(11, 5);
        var rows = Tensor.Create<double>(
            [0.1, 0.8, 0, double.NaN, 0, 0.5, double.NaN, 0.25, 1, 1, double.NaN, 0.1, 1, 0, 0], [3, 5]);
        var plan = TreeRegressors.RegressionTree(maxLeaves: 16, maxDepth: 5);
        Check(plan.Fit(x, y, cancellationToken: Token), reference, rows);
        var model = TreeRegressors.BoostedTrees(12, tree: plan).Fit(x, y, cancellationToken: Token);
        Assert.NotEqual(0, model.StartingValue);
        var before = Check(model, reference, rows);
        using var stream = new MemoryStream();
        model.Save(stream);
        stream.Position = 0;
        var after = Check(BoostedTreesRegressionModel.Load(stream), reference, rows);
        Assert.Equal(before.BaseValue, after.BaseValue);
        Assert.Equal(before.Values, after.Values);
    }

    [Theory]
    [InlineData(2, 2, 1)]
    [InlineData(8, 2, 16)]
    [InlineData(8, 6, 1)]
    [InlineData(8, 6, 16)]
    public void CompleteTreesMatchEveryEnumeratedContribution(int width, int depth, int trees)
    {
        var data = TreeShapWorkload.Create(width, depth, trees, 16);
        Check(data.Model, data.Reference, data.Queries);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void TheWideEnsembleMatchesEnumerationOneTreeAtATime()
    {
        var (model, reference, rows) = TreeShapWorkload.Create(64, 6, 16, 64);
        var forest = Assert.IsType<BoostedTreesRegressionModel>(model);
        var actual = InterventionalTreeShap.Explain(forest, reference, rows);
        var baseline = forest.StartingValue;
        var expected = new double[actual.Values.Length];
        var nodes = forest.Nodes.ToArray();
        for (var i = 0; i < forest.TreeCount; i++)
        {
            // Only six columns affect this tree. Switching all the others together still gives zero.
            var root = forest.Roots[i];
            var end = i + 1 == forest.TreeCount ? nodes.Length : forest.Roots[i + 1];
            var active = nodes[root..end].Where(n => n.Left != 0).Select(n => n.Column).Distinct().ToArray();
            Assert.Equal(6, active.Length);
            int[][] groups = [.. active.Select(column => new[] { column }), [.. Enumerable.Range(0, 64).Except(active)]];
            var tree = new BoostedTreesRegressionModel(0, [root], nodes, new double[64], report: null);
            var result = Shap.Exact(tree, reference, rows, groups, cancellationToken: Token);
            baseline += result.BaseValue;
            for (var row = 0; row < result.Predictions.Length; row++)
            {
                Assert.Equal(0, result.Values[row, active.Length], Tolerance);
                for (var j = 0; j < active.Length; j++)
                {
                    expected[row * 64 + active[j]] += result.Values[row, j];
                }
            }
        }

        Assert.Equal(baseline, actual.BaseValue, Tolerance);
        double maximum = 0;
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual.Values[i], Tolerance);
            maximum = Math.Max(maximum, Math.Abs(expected[i] - actual.Values[i]));
        }

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"Wide differences: base {Math.Abs(baseline - actual.BaseValue):E3}, contribution {maximum:E3}");
    }

    private static InterventionalTreeShap Check(IRegressionModel model, Tensor<double> reference, Tensor<double> rows)
    {
        var expected = Shap.Exact(model, reference, rows, cancellationToken: Token);
        var actual = InterventionalTreeShap.Explain(model, reference, rows);
        Assert.Equal(expected.BaseValue, actual.BaseValue, Tolerance);
        Assert.Equal(expected.Predictions.Length, actual.Predictions.Length);
        Assert.Equal(expected.InputCount * expected.Predictions.Length, actual.Values.Length);
        double maximum = 0;
        for (var row = 0; row < actual.Predictions.Length; row++)
        {
            Assert.Equal(expected.Predictions[row], actual.Predictions[row], Tolerance);
            var sum = actual.BaseValue;
            for (var column = 0; column < expected.InputCount; column++)
            {
                var value = actual.Values[row * expected.InputCount + column];
                Assert.Equal(expected.Values[row, column], value, Tolerance);
                maximum = Math.Max(maximum, Math.Abs(expected.Values[row, column] - value));
                sum += value;
            }

            Assert.Equal(actual.Predictions[row], sum, Tolerance);
        }

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"Maximum differences: base {Math.Abs(expected.BaseValue - actual.BaseValue):E3}, contribution {maximum:E3}");
        return actual;
    }
}
