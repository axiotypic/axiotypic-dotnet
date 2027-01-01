// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.MachineLearning.Explainability;
using static Axiotypic.MachineLearning.Trees.BoostedTreesTests;

namespace Axiotypic.MachineLearning.Trees;

public sealed class TreeShapTests
{
    private const double Tolerance = 1e-11;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void BothFitsUseTheMeanOfTheSameFourReferenceRows()
    {
        var x = Column(1, 2, 3, 4);
        double[] y = [0, 0, 10, 10];
        var tree = TreeRegressors.RegressionTree(maxLeaves: 2);
        var model = TreeRegressors.BoostedTrees(trees: 2, learningRate: 0.5, tree: tree).Fit(x, y, cancellationToken: Token);
        var rows = Column(1, 4);
        var result = TreeShap.Exact(model, x, rows, cancellationToken: Token);
        Assert.Equal(5, result.BaseValue);
        Assert.Equal([-3.75], result.GetValues(0).ToArray());
        Assert.Equal([3.75], result.GetValues(1).ToArray());
        Assert.Equal(6, result.EvaluationCount);
        // Six scores visit four nodes each. Of eight pairs, four agree and four split in both trees.
        Assert.Equal(24 + 4 * 4 + 4 * 6, result.NodeVisits);
        var single = TreeShap.Exact(tree.Fit(x, y, cancellationToken: Token), x, rows, cancellationToken: Token);
        Assert.Equal(5, single.BaseValue);
        Assert.Equal(-5, single.Values[0, 0]);
    }

    [Fact]
    public void AConstantEnsembleUsesItsStartWithoutAnyNodes()
    {
        var model = new BoostedTreesRegressionModel(19, [], [], [0], null);
        var result = TreeShap.Exact(model, Column(1, 2), Column(double.NaN), cancellationToken: Token);
        Assert.Equal(19, result.BaseValue);
        Assert.Equal(19, result.Predictions[0]);
        Assert.Equal(0, result.Values[0, 0]);
        Assert.Equal(0, result.NodeVisits);
    }

    [Fact]
    public void SplittingAtTheCutIncludesEqualityAndFollowsEitherMissingDirection()
    {
        foreach (var missingLeft in new[] { true, false })
        {
            var model = new RegressionTreeModel(2, [new(2, 0, 1, 0, 2, missingLeft), new(1, -4), new(1, 6)]);
            var reference = Tensor.Create<double>([2, 7], [1, 2]);
            var rows = Tensor.Create<double>([double.NaN, 5, Math.BitIncrement(2), 7], [2, 2]);
            var result = TreeShap.Exact(model, reference, rows, cancellationToken: Token);
            Assert.Equal(-4, result.BaseValue);
            Assert.Equal(missingLeft ? 0 : 10, result.Values[0, 0]);
            Assert.Equal(10, result.Values[1, 0]);
            Assert.Equal(0, result.Values[0, 1]);
            Assert.Equal(0, result.Values[1, 1]);
        }
    }

    [Fact]
    public void ACommonOffsetCannotObscureSmallChanges()
    {
        // The rightmost leaf needs all three inputs. Each receives a third of its extra unit.
        var offset = Math.ScaleB(1, 50);
        var model = Chain(3, offset, offset + 1);
        var result = TreeShap.Exact(model, Matrix(3, 0), Matrix(3, 1), cancellationToken: Token);
        Assert.Equal(offset, result.BaseValue);
        foreach (var change in result.GetValues(0))
        {
            Assert.Equal(1d / 3, change, Tolerance);
        }

        Assert.Equal(offset + 1, result.Predictions[0]);
        Assert.Equal(result.Predictions[0], result.BaseValue + result.GetValues(0).ToArray().Sum(),
            2 * (Math.BitIncrement(offset) - offset));
    }

    [Fact]
    public void ALargeLeafCannotEraseASmallChangeOnAnotherBranch()
    {
        // Input 1 gives a change of one if it enters first and zero if it enters second.
        var model = new RegressionTreeModel(2,
        [
            new(3, 0, 1), new(2, 0, 3, 1), new(1, 1e16), new(1, 0), new(1, 1),
        ]);
        var result = TreeShap.Exact(model, Matrix(2, 0), Matrix(2, 1), cancellationToken: Token);
        Assert.Equal(0.5, result.Values[0, 1], Tolerance);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void LargeLeavesThatCancelKeepSmallValuesForEitherOrderOfSplits(int root)
    {
        // Rows 00, 01, 10 and 11 give 1e16, 0, 1 and 1e16. Each input enters first in half of the orders. Input 0 adds
        // 1 - 1e16 first or 1e16 second. Input 1 adds -1e16 first or 1e16 - 1 second. But 1e16 - 1 rounds to 1e16.
        var model = root == 0 ? TreeShapInteractionTests.Complete([0, 1], 1e16, 0, 1, 1e16)
            : TreeShapInteractionTests.Complete([1, 0], 1e16, 1, 0, 1e16);
        var result = TreeShap.Exact(model, Matrix(2, 0), Matrix(2, 1), cancellationToken: Token);
        Assert.Equal([0.5, -0.5], result.GetValues(0).ToArray());
    }

    [Fact]
    public void LargeProductsThatCancelKeepWhatTheirRoundingLoses()
    {
        // Input 2 adds 1e16 if it enters first and -1e16 - 2 if it enters last. Each has a weight of 1/3. Both changes are
        // exact, but their products with the weight are not.
        var model = TreeShapInteractionTests.Complete([0, 1, 2], 0, 1e16, 0, 0, 0, 0, 0, -1e16 - 2);
        var result = TreeShap.Exact(model, Matrix(3, 0), Matrix(3, 1), cancellationToken: Token);
        Assert.Equal(-2d / 3, result.Values[0, 2], Tolerance);
    }

    [Fact]
    public void AnInputKeepsItsSmallValueWhenItCannotChangeAMuchLargerLeaf()
    {
        // Input 2 adds -1e17 if it enters first and 1e17 if it enters last. In between it adds 0 after input 1, where both
        // leaves are 1e34, and 2 after input 0. The weights are 1/3, 1/3, 1/6 and 1/6.
        var model = TreeShapInteractionTests.Complete([0, 1, 2], 0, -1e17, 1e34, 1e34, 0, 2, 0, 1e17);
        var result = TreeShap.Exact(model, Matrix(3, 0), Matrix(3, 1), cancellationToken: Token);
        Assert.Equal(1d / 3, result.Values[0, 2], Tolerance);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void TheSmallestValuesSurviveHalvingForEitherOrderOfSplits(int root)
    {
        // Input 0 always adds four times the smallest number, and input 1 twice. Half of an odd multiple is not exact.
        const double Smallest = double.Epsilon;
        var model = root == 0 ? TreeShapInteractionTests.Complete([0, 1], -Smallest, Smallest, 3 * Smallest, 5 * Smallest)
            : TreeShapInteractionTests.Complete([1, 0], -Smallest, 3 * Smallest, Smallest, 5 * Smallest);
        var result = TreeShap.Exact(model, Matrix(2, 0), Matrix(2, 1), cancellationToken: Token);
        Assert.Equal([4 * Smallest, 2 * Smallest], result.GetValues(0).ToArray());
    }

    [Fact]
    public void ADifferenceFromTheLargestNumberStaysInRange()
    {
        // This difference rounds. Adding it back to double.MaxValue / 9 would give infinity.
        const double Leaf = double.MaxValue / 9;
        var result = TreeShap.Exact(Chain(1, double.MaxValue, Leaf), Column(0), Column(1), cancellationToken: Token);
        Assert.Equal(Leaf - double.MaxValue, result.Values[0, 0]);
    }

    [Fact]
    public void ARepresentableDifferenceSurvivesAtTheSmallestScale()
    {
        var result = TreeShap.Exact(Chain(1, 0, double.Epsilon), Column(0), Column(1), cancellationToken: Token);
        Assert.Equal(double.Epsilon, result.Values[0, 0]);
    }

    [Fact]
    public void OppositeLargeReferenceChangesRetainTheSmallMiddleTerm()
    {
        var model = new RegressionTreeModel(1,
        [
            new(4, 0, 1, 0, 1), new(2, 0, 3, 0, 0), new(2, 0, 5, 0, 2),
            new(1, 1e16), new(1, -1), new(1, -1e16), new(1, 0),
        ]);
        var result = TreeShap.Exact(model, Column(0, 1, 2), Column(3), cancellationToken: Token);
        Assert.Equal(-1d / 3, result.BaseValue, Tolerance);
        Assert.Equal(1d / 3, result.Values[0, 0], Tolerance);
        Assert.Equal(result.Predictions[0], result.BaseValue + result.Values[0, 0]);
    }

    [Fact]
    public void AveragingCanBringAnExtremeDifferenceBackIntoRange()
    {
        var model = new RegressionTreeModel(1, [new(2, 0, 1), new(1, double.MinValue), new(1, double.MaxValue)]);
        var result = TreeShap.Exact(model, Column(0, 1), Column(1), cancellationToken: Token);
        Assert.Equal(0, result.BaseValue);
        Assert.Equal(double.MaxValue, result.Values[0, 0]);
        Assert.Throws<OverflowException>(() => TreeShap.Exact(model, Column(0), Column(1), cancellationToken: Token));
        var huge = new BoostedTreesRegressionModel(double.MaxValue, [0], [new(double.MaxValue, 0, 0, false)], [0], null);
        Assert.Throws<OverflowException>(() => TreeShap.Exact(huge, Column(0), Column(1), cancellationToken: Token));
    }

    [Fact]
    public void DeepPathsUseOneFramePerDisagreementWithoutRecursion()
    {
        const int Depth = 16_384;
        var model = Chain(Depth, 0, 1);
        var result = TreeShap.Exact(model, Matrix(Depth, 0), Matrix(Depth, 1), cancellationToken: Token);
        Assert.Equal(3 * Depth + 4, result.NodeVisits);
        foreach (var change in result.GetValues(0))
        {
            Assert.Equal(1d / Depth, change, Tolerance);
        }

        Assert.Equal(1, result.GetValues(0).ToArray().Sum(), Tolerance);
    }

    [Theory]
    [InlineData(1200, 1e300)]
    [InlineData(1020, double.MaxValue)]
    public void TinyPathProbabilityCanStillMultiplyALargeLeaf(int depth, double leaf)
    {
        // The last leaf needs half of the columns from each row. At 1,200 columns the probability alone rounds to zero.
        // At 1,020 the walk scales it up to more than one, so its product with the largest leaf could overflow.
        var model = Chain(depth, 0, leaf);
        var reference = Tensor.Create(Enumerable.Range(0, depth).Select(i => (double)(i % 2)).ToArray(), [1, depth]);
        var rows = Tensor.Create(Enumerable.Range(0, depth).Select(i => 1d - i % 2).ToArray(), [1, depth]);
        var result = TreeShap.Exact(model, reference, rows, cancellationToken: Token);
        var share = leaf / (depth / 2);
        for (var i = 1; i <= depth / 2; i++)
        {
            share *= (double)i / (depth / 2 + i);
        }

        Assert.True(share > 0);
        Assert.Equal(1, result.Values[0, depth - 2] / share, Tolerance);
        Assert.Equal(-1, result.Values[0, depth - 1] / share, Tolerance);
    }

    [Fact]
    public void LimitsIncludeBothPredictionsAndTheMixedWalk()
    {
        var model = Chain(1, 0, 3);
        var bytes = 2 * sizeof(double) + 3 * sizeof(int) + TreeShapWalk.WorkspaceBytes(new FittedTrees(model));
        var limits = new TreeShapLimits { MaxEvaluations = 2, MaxNodeVisits = 7, MaxBytes = bytes };
        ShapResult Run(TreeShapLimits budget) => TreeShap.Exact(model, Column(0), Column(1), budget, Token);
        Assert.Equal(7, Run(limits).NodeVisits);
        Assert.Throws<NotSupportedException>(() => Run(limits with { MaxNodeVisits = 6 }));
        Assert.Throws<NotSupportedException>(() => Run(limits with { MaxEvaluations = 1 }));
        Assert.Throws<NotSupportedException>(() => Run(limits with { MaxBytes = bytes - 1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Run(limits with { MaxNodeVisits = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Run(limits with { MaxEvaluations = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Run(limits with { MaxBytes = 0 }));
    }

    [Fact]
    public void CancellationInterruptsOneLongMixedPath()
    {
        const int Depth = 4096;
        var model = Chain(Depth, 0, 1);
        var reference = Matrix(Depth, 0).AsReadOnlyTensorSpan();
        var rows = Matrix(Depth, 1).AsReadOnlyTensorSpan();
        using var source = new CancellationTokenSource();
        var walk = new TreeShapWalk(new FittedTrees(model), reference, rows, int.MaxValue, source.Token);
        Assert.Equal(0, walk.Predict(reference, 0));
        source.Cancel();
        try
        {
            walk.Explain(0, 1, new double[Depth]);
            Assert.Fail("The canceled walk finished the entire tree.");
        }
        catch (OperationCanceledException error)
        {
            Assert.Equal(source.Token, error.CancellationToken);
            Assert.InRange(walk.Visits, 2, 1024);
        }
    }

    [Fact]
    public void OtherRegressorsRequireTheGeneralMethods()
    {
        var x = Column(1, 2, 3);
        var fit = Regressors.OrdinaryLeastSquares().Fit(x, [2, 4, 6], cancellationToken: Token);
        Assert.Throws<NotSupportedException>(() => TreeShap.Exact(fit, x, x, cancellationToken: Token));
    }

    [Fact]
    public void InvalidFeaturesShapesAndCancellationFailWithoutAResult()
    {
        var model = Chain(1, 0, 1);
        Assert.Throws<ArgumentException>("rows", () => TreeShap.Exact(model, Column(0), Column(double.PositiveInfinity), cancellationToken: Token));
        Assert.Throws<ArgumentException>("reference", () => TreeShap.Exact(model, Column(double.NegativeInfinity), Column(0), cancellationToken: Token));
        Assert.Throws<ArgumentException>("rows", () => TreeShap.Exact(model, Column(0), Matrix(2, 0), cancellationToken: Token));
        Assert.Throws<ArgumentException>("reference", () => TreeShap.Exact(model, Column(), Column(0), cancellationToken: Token));
        using var source = new CancellationTokenSource();
        source.Cancel();
        var error = Assert.Throws<OperationCanceledException>(() =>
            TreeShap.Exact(model, Column(0), Column(1), cancellationToken: source.Token));
        Assert.Equal(source.Token, error.CancellationToken);
    }

    private static Tensor<double> Matrix(int width, double value) =>
        Tensor.Create(Enumerable.Repeat(value, width).ToArray(), [1, width]);

    private static RegressionTreeModel Chain(int depth, double left, double right)
    {
        var nodes = new TreeNode[2 * depth + 1];
        for (var i = 0; i < depth; i++)
        {
            nodes[2 * i] = new TreeNode(depth + 1 - i, 0, 2 * i + 1, i);
            nodes[2 * i + 1] = new TreeNode(1, left);
        }

        nodes[^1] = new TreeNode(1, right);
        return new RegressionTreeModel(depth, nodes);
    }
}
