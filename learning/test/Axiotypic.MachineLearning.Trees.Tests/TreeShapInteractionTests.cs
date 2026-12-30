// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Content;
using Axiotypic.Numerics.RandomNumbers;
using static Axiotypic.MachineLearning.Trees.BoostedTreesTests;

namespace Axiotypic.MachineLearning.Trees;

public sealed class TreeShapInteractionTests
{
    // The issue for this feature set both tolerances before there were any results.
    private const double Tolerance = 1e-10;
    private const double RelativeTolerance = 1e-9;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Returns 1 if both inputs are 1, and otherwise 0.
    private static RegressionTreeModel Both => new(2,
        [new(4, 0, 1, 0, 0.5), new(2, 0), new(2, 0, 3, 1, 0.5), new(1, 0), new(1, 1)]);

    // The package guide and the documentation of the method show this example.
    [Fact]
    public void TwoInputsThatOnlyActTogetherShareTheWholeEffect()
    {
        var x = Matrix(2, 0, 0, 0, 1, 1, 0, 1, 1);
        foreach (var model in new[] { Both, TreeRegressors.RegressionTree().Fit(x, [0, 0, 0, 1], cancellationToken: Token) })
        {
            var result = TreeShap.Interactions(model, Matrix(2, 0, 0), Matrix(2, 1, 1), cancellationToken: Token);
            Assert.Equal(0, result.BaseValue);
            Assert.Equal([1.0], result.Predictions.ToArray());
            Assert.Equal([0.0, 0.5], result.GetValues(0, 0).ToArray());
            Assert.Equal([0.5, 0.0], result.GetValues(0, 1).ToArray());
            Assert.Equal(0.5, result.Values[0, 1, 0]);
            Assert.Equal([0, 1], result.Inputs.ToArray());
            Assert.Equal([0.0], result.OtherContributions.ToArray());
            Assert.Equal(1, result.ReferenceCount);
            Assert.Equal([new TreeShapPair(0, 1, 1)], result.RankPairs());
        }
    }

    [Fact]
    public void InputsThatAddUpHaveNoInteraction()
    {
        // The leaves are 0, 1, 10 and 11, so input 0 always adds 10 and input 1 always adds 1.
        var model = new RegressionTreeModel(2,
        [
            new(4, 0, 1, 0, 0.5), new(2, 0, 3, 1, 0.5), new(2, 0, 5, 1, 0.5), new(1, 0), new(1, 1), new(1, 10), new(1, 11),
        ]);
        var result = TreeShap.Interactions(model, Matrix(2, 0, 0, 0, 1, 1, 0), Matrix(2, 1, 1), cancellationToken: Token);
        Assert.Equal(0, result.Values[0, 0, 1], Tolerance);
        Assert.Equal(20d / 3, result.Values[0, 0, 0], Tolerance);
        Assert.Equal(2d / 3, result.Values[0, 1, 1], Tolerance);
    }

    [Fact]
    public void ThreeInputsThatOnlyActTogetherLeaveANegativeDiagonal()
    {
        // Each SHAP value is 1/3. A pair matters if the third input is already in place, which is half of the time.
        var result = TreeShap.Interactions(Chain(3, 0, 1), Matrix(3, 0, 0, 0), Matrix(3, 1, 1, 1), cancellationToken: Token);
        for (var i = 0; i < 3; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                Assert.Equal(i == j ? -1d / 6 : 1d / 4, result.Values[0, i, j], Tolerance);
            }
        }
    }

    // Narrow inputs repeat columns on a path, because each complete tree has a split on every level.
    [Theory]
    [InlineData(1, 3, 1, false)]
    [InlineData(2, 6, 4, false)]
    [InlineData(3, 6, 16, false)]
    [InlineData(5, 6, 1, false)]
    [InlineData(8, 6, 1, false)]
    [InlineData(8, 6, 16, false)]
    [InlineData(4, 6, 1, true)]
    [InlineData(8, 6, 16, true)]
    public void EveryCellMatchesTheListOfAllSubsets(int width, int depth, int trees, bool fitted)
    {
        var data = TreeShapWorkload.Create(width, depth, trees, 16, fitted);
        var largest = CheckEveryCell(data.Model, data.Reference, data.Queries);

        // Zeros must not pass.
        Assert.True(width == 1 || largest > 1e-3, $"The largest interaction is {largest}.");
    }

    [Fact]
    public void RandomTreesWithRepeatedSplitsAndMissingValuesMatchTheListOfAllSubsets()
    {
        double largest = 0;
        for (var seed = 1UL; seed <= 150; seed++)
        {
            var random = new Philox(seed);
            var width = 2 + (int)(random.NextDouble() * 7);
            List<TreeNode> nodes = [default];
            Grow(0, 0, ref random);
            try
            {
                largest = Math.Max(largest, CheckEveryCell(new RegressionTreeModel(width, [.. nodes]), Sample(5, ref random),
                    Sample(3, ref random)));
            }
            catch (Exception error)
            {
                throw new InvalidOperationException($"Seed {seed} failed.", error);
            }

            void Grow(int index, int depth, ref Philox generator)
            {
                if (depth == 9 || (depth > 1 && generator.NextDouble() < 0.3))
                {
                    nodes[index] = new TreeNode(1, 2 * generator.NextDouble() - 1);
                    return;
                }

                var left = nodes.Count;
                nodes.AddRange([default, default]);
                nodes[index] = new TreeNode(1, 0, left, (int)(generator.NextDouble() * width), generator.NextDouble(),
                    generator.NextDouble() < 0.5);
                Grow(left, depth + 1, ref generator);
                Grow(left + 1, depth + 1, ref generator);
            }

            Tensor<double> Sample(int rows, ref Philox generator)
            {
                var values = new double[rows * width];
                for (var i = 0; i < values.Length; i++)
                {
                    var value = generator.NextDouble();
                    values[i] = value < 0.1 ? double.NaN : value;
                }

                return Matrix(width, values);
            }
        }

        Assert.True(largest > 0.1, $"The largest interaction is {largest}.");
    }

    [Fact]
    public void TablesOfALargeEnsembleAddUpToTheExactValuesAndTheDifference()
    {
        const int Width = 6;
        var (x, y) = MakeData(256, Width);
        var model = TreeRegressors.BoostedTrees(120, tree: TreeRegressors.RegressionTree(maxLeaves: 16)).Fit(x, y, cancellationToken: Token);
        Assert.Equal(120, model.TreeCount);
        var (reference, _) = MakeData(20, Width);
        var (rows, _) = MakeData(5, Width);
        var exact = TreeShap.Exact(model, reference, rows, cancellationToken: Token);
        var result = TreeShap.Interactions(model, reference, rows, cancellationToken: Token);
        Assert.Equal(exact.BaseValue, result.BaseValue);
        Assert.Equal(exact.Predictions.ToArray(), result.Predictions.ToArray());
        Assert.Equal(exact.NodeVisits, result.NodeVisits);
        for (var row = 0; row < 5; row++)
        {
            double total = 0;
            double pairs = 0;
            for (var i = 0; i < Width; i++)
            {
                var sum = result.GetValues(row, i).ToArray().Sum();
                Assert.InRange(Math.Abs(sum - exact.Values[row, i]), 0, RelativeTolerance * Math.Abs(exact.Values[row, i]));
                total += sum;
                pairs += Math.Abs(sum - result.Values[row, i, i]);
            }

            var difference = result.Predictions[row] - result.BaseValue;
            Assert.InRange(Math.Abs(total - difference), 0, RelativeTolerance * Math.Abs(difference));
            Assert.True(pairs > 1e-3);
        }
    }

    [Fact]
    public void AnInputThatTheModelNeverUsesHasZerosInItsRowAndColumn()
    {
        const int Unused = 1;
        var (data, y) = MakeData(128, 3);
        var x = Matrix(4, [.. Enumerable.Range(0, 128 * 4).Select(i => i % 4 == Unused ? 7 : data[i / 4, i % 4 == 0 ? 0 : i % 4 - 1])]);
        var model = TreeRegressors.BoostedTrees(10).Fit(x, y, cancellationToken: Token);
        Assert.Equal(0, model.SplitCounts[Unused]);

        // The query and the reference differ in the unused input too.
        var result = TreeShap.Interactions(model, Matrix(4, 0.1, 5, 0.2, 0.3), Matrix(4, 0.9, 6, 0.8, 0.7), cancellationToken: Token);
        for (var other = 0; other < 4; other++)
        {
            Assert.Equal(0, result.Values[0, Unused, other]);
            Assert.Equal(0, result.Values[0, other, Unused]);
        }

        Assert.NotEqual(0, result.Values[0, 0, 2]);
    }

    [Fact]
    public void ChoosingInputsKeepsTheirCellsAndMovesOtherInteractionsToTheDiagonal()
    {
        var data = TreeShapWorkload.Create(8, 6, 16, 16);
        int[] inputs = [6, 1, 3];
        var all = TreeShap.Interactions(data.Model, data.Reference, data.Queries, cancellationToken: Token);
        var some = TreeShap.Interactions(data.Model, data.Reference, data.Queries, inputs, cancellationToken: Token);
        var exact = TreeShap.Exact(data.Model, data.Reference, data.Queries, cancellationToken: Token);
        inputs[0] = 0;
        Assert.Equal([6, 1, 3], some.Inputs.ToArray());
        Assert.Equal(all.NodeVisits, some.NodeVisits);
        for (var row = 0; row < some.Predictions.Length; row++)
        {
            double total = 0;
            for (var i = 0; i < 3; i++)
            {
                for (var j = 0; j < 3; j++)
                {
                    if (i != j)
                    {
                        Assert.Equal(all.Values[row, some.Inputs[i], some.Inputs[j]], some.Values[row, i, j]);
                    }

                    total += some.Values[row, i, j];
                }

                Assert.Equal(exact.Values[row, some.Inputs[i]], some.GetValues(row, i).ToArray().Sum(), Tolerance);
            }

            int[] rest = [0, 2, 4, 5, 7];
            Assert.Equal(all.Values[row, 6, 6] + rest.Sum(column => all.Values[row, 6, column]), some.Values[row, 0, 0], Tolerance);
            Assert.Equal(rest.Sum(column => exact.Values[row, column]), some.OtherContributions[row], Tolerance);
            Assert.Equal(some.Predictions[row] - some.BaseValue, total + some.OtherContributions[row], Tolerance);
        }

        // With one input there are no pairs, so the table holds its SHAP value.
        var single = TreeShap.Interactions(data.Model, data.Reference, data.Queries, [4], cancellationToken: Token);
        Assert.Equal(exact.Values[2, 4], single.Values[2, 0, 0]);
        Assert.Empty(single.RankPairs());
    }

    [Fact]
    public void AConstantModelGivesOnlyZeros()
    {
        var result = TreeShap.Interactions(new BoostedTreesRegressionModel(19, [], [], [0, 0], null), Matrix(2, 1, 2),
            Matrix(2, 3, double.NaN), cancellationToken: Token);
        Assert.Equal(19, result.BaseValue);
        Assert.Equal(19, result.Predictions[0]);
        Assert.Equal([0.0, 0], result.GetValues(0, 0).ToArray());
        Assert.Equal([0.0, 0], result.GetValues(0, 1).ToArray());
        Assert.Equal(0, result.NodeVisits);
    }

    [Fact]
    public void ACommonOffsetCannotObscureASmallInteraction()
    {
        var offset = Math.ScaleB(1, 50);
        var result = TreeShap.Interactions(Chain(3, offset, offset + 1), Matrix(3, 0, 0, 0), Matrix(3, 1, 1, 1), cancellationToken: Token);
        Assert.Equal(1d / 4, result.Values[0, 0, 2], Tolerance);
        Assert.Equal(-1d / 6, result.Values[0, 1, 1], Tolerance);
    }

    [Fact]
    public void ALargeLeafCannotEraseASmallInteractionOnAnotherBranch()
    {
        // Inputs 1 and 2 only matter together, and only while input 0 comes from the reference. Input 0 switches to a
        // large leaf. The pair acts before that switch in half of the orders.
        var model = new RegressionTreeModel(3,
        [
            new(4, 0, 1, 0, 0.5), new(3, 0, 3, 1, 0.5), new(1, 1e16), new(1, 0), new(2, 0, 5, 2, 0.5), new(1, 0), new(1, 1),
        ]);
        var result = TreeShap.Interactions(model, Matrix(3, 0, 0, 0), Matrix(3, 1, 1, 1), cancellationToken: Token);
        Assert.Equal(0.25, result.Values[0, 1, 2], Tolerance);
    }

    [Fact]
    public void LargeLeavesThatCancelKeepASmallInteractionForEitherOrderOfSplits()
    {
        // Input 0 adds 1 while input 1 is 0, and nothing once input 1 is 1. The interaction is -1, but 1e16 - 1 rounds
        // to 1e16. Rows of the table do not show a lost interaction, because the diagonal absorbs it.
        var x = Matrix(2, 0, 0, 0, 1, 1, 0, 1, 1, 0, 2, 1, 2);
        var fitted = TreeRegressors.RegressionTree().Fit(x, [0, 1e16, 1, 1e16, -1e17, 1e17], cancellationToken: Token);
        foreach (var model in new[] { fitted, Complete([0, 1], 0, 1e16, 1, 1e16), Complete([1, 0], 0, 1, 1e16, 1e16) })
        {
            var result = TreeShap.Interactions(model, Matrix(2, 0, 0), Matrix(2, 1, 1), cancellationToken: Token);
            Assert.Equal([1, -0.5], result.GetValues(0, 0).ToArray());
            Assert.Equal([-0.5, 1e16], result.GetValues(0, 1).ToArray());
            Assert.Equal([new TreeShapPair(0, 1, 1)], result.RankPairs());
        }

        // While input 0 is 0, inputs 1 and 2 interact by 1e16 - 1. Once it is 1, they interact by -1e16. Each has a
        // weight of 1/2, so the whole is -1/2.
        var three = Complete([0, 1, 2], 0, 0, 1, 1e16, 0, 0, 1e16, 0);
        Assert.Equal(-0.25, TreeShap.Interactions(three, Matrix(3, 0, 0, 0), Matrix(3, 1, 1, 1), cancellationToken: Token).Values[0, 1, 2]);

        // Inputs 2 and 3 interact by 1e16 while inputs 0 and 1 are 0, and by -1e16 - 2 once both are 1. Each has a weight
        // of 1/3, so the products round too.
        var four = Complete([0, 1, 2, 3], 0, 0, 0, 1e16, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, -1e16 - 2);
        var last = TreeShap.Interactions(four, Matrix(4, 0, 0, 0, 0), Matrix(4, 1, 1, 1, 1), cancellationToken: Token).Values[0, 2, 3];
        Assert.Equal(-1d / 3, last, Tolerance);
    }

    [Fact]
    public void APairKeepsItsSmallInteractionWhenItCannotChangeAMuchLargerLeaf()
    {
        // Inputs 2 and 3 interact by -1e17 while inputs 0 and 1 are 0, and by 1e17 once both are 1. Each has a weight of
        // 1/3. They interact by 2 if only input 0 is 1, and by 0 if only input 1 is, where all four leaves are 1e34. Each
        // has a weight of 1/6.
        var model = Complete([0, 1, 2, 3], 0, 0, 0, -1e17, 1e34, 1e34, 1e34, 1e34, 0, 0, 0, 2, 0, 0, 0, 1e17);
        var result = TreeShap.Interactions(model, Matrix(4, 0, 0, 0, 0), Matrix(4, 1, 1, 1, 1), cancellationToken: Token);
        Assert.Equal(1d / 6, result.Values[0, 2, 3], Tolerance);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void TheSmallestInteractionSurvivesHalvingAndAveraging(int root)
    {
        // Each of the two branches adds the smallest positive number to the interaction, so each half alone rounds to zero.
        const double Smallest = double.Epsilon;
        var equal = TreeShap.Interactions(Complete([root, 1 - root], Smallest, 0, 0, Smallest), Matrix(2, 0, 0), Matrix(2, 1, 1), cancellationToken: Token);
        Assert.Equal([-Smallest, Smallest], equal.GetValues(0, 0).ToArray());
        Assert.Equal([Smallest, -Smallest], equal.GetValues(0, 1).ToArray());
        Assert.Equal([new TreeShapPair(0, 1, 2 * Smallest)], equal.RankPairs());

        // The interactions for the two rows are twice the smallest number and zero.
        var rows = TreeShap.Interactions(Chain(2, 0, 2 * Smallest), Matrix(2, 0, 0), Matrix(2, 1, 1, 0, 0), cancellationToken: Token);
        Assert.Equal(Smallest, rows.Values[0, 0, 1]);
        Assert.Equal(0, rows.Values[1, 0, 1]);
        Assert.Equal([new TreeShapPair(0, 1, Smallest)], rows.RankPairs());
    }

    [Theory]
    [InlineData(3, 5)]
    [InlineData(1, 3)]
    public void TheSmallestInteractionSurvivesWhenHalvesOfTheLeavesRound(int one, int both)
    {
        // The leaves are multiples of the smallest number. Inputs 1 and 2 interact by twice that number for either value of
        // input 0, so the cell is the number itself. Half of an odd multiple is not exact.
        const double Smallest = double.Epsilon;
        var model = Complete([0, 1, 2], 0, 0, one * Smallest, both * Smallest, 0, 0, one * Smallest, both * Smallest);
        var result = TreeShap.Interactions(model, Matrix(3, 0, 0, 0), Matrix(3, 1, 1, 1), cancellationToken: Token);
        Assert.Equal(Smallest, result.Values[0, 1, 2]);
    }

    [Fact]
    public void ATinyPathProbabilityCanStillMultiplyALargeLeaf()
    {
        const int Half = 600;
        // The last leaf needs 600 columns from each row, so its probability alone rounds to zero. Odd columns come from
        // the reference. By the formula for one leaf, each SHAP value is plus or minus the share. The cell is the share
        // times 600/599 for two columns from the same row, and minus the share for one from each.
        var reference = Matrix(2 * Half, [.. Enumerable.Range(0, 2 * Half).Select(i => (double)(i % 2))]);
        var rows = Matrix(2 * Half, [.. Enumerable.Range(0, 2 * Half).Select(i => 1d - i % 2)]);
        var share = 1e300 / Half;
        for (var i = 1; i <= Half; i++)
        {
            share *= (double)i / (Half + i);
        }

        int[] inputs = [2 * Half - 1, 0, 1, 2 * Half - 2];
        var result = TreeShap.Interactions(Chain(2 * Half, 0, 1e300), reference, rows, inputs, cancellationToken: Token);
        Assert.Equal((double)Half / (Half - 1), result.Values[0, 0, 2] / share, Tolerance);
        Assert.Equal((double)Half / (Half - 1), result.Values[0, 1, 3] / share, Tolerance);
        Assert.Equal(-1, result.Values[0, 0, 1] / share, Tolerance);
        Assert.Equal(-1, result.Values[0, 2, 3] / share, Tolerance);
    }

    [Fact]
    public void OppositeExtremesHaveAFiniteInteractionAndOverflowIsAnError()
    {
        // Switching both inputs goes from the lowest number to the highest. Switching either one alone stays at zero.
        var model = new RegressionTreeModel(2,
        [
            new(4, 0, 1, 0, 0.5), new(2, 0, 3, 1, 0.5), new(2, 0, 5, 1, 0.5),
            new(1, double.MinValue), new(1, 0), new(1, 0), new(1, double.MaxValue),
        ]);
        var result = TreeShap.Interactions(model, Matrix(2, 0, 0, 1, 1), Matrix(2, 1, 1), cancellationToken: Token);
        Assert.Equal(0, result.Values[0, 0, 1]);
        Assert.Equal(double.MaxValue / 2, result.Values[0, 0, 0]);

        // Input 1 moves the prediction from the lowest number to the highest once input 0 is in place. The interaction is
        // twice the largest number, so each cell can still hold its half.
        var step = new RegressionTreeModel(2,
            [new(3, 0, 1, 0, 0.5), new(1, 0), new(2, 0, 3, 1, 0.5), new(1, double.MinValue), new(1, double.MaxValue)]);
        var halves = TreeShap.Interactions(step, Matrix(2, 0, 0), Matrix(2, 1, 1), cancellationToken: Token);
        Assert.Equal([double.MinValue, double.MaxValue], halves.GetValues(0, 0).ToArray());
        Assert.Equal([double.MaxValue, 0], halves.GetValues(0, 1).ToArray());
        Assert.Throws<OverflowException>(() => halves.RankPairs());
        Assert.Throws<OverflowException>(() => halves.ToContent(new ContentOptions { MaxRows = 1 }));

        // The mean over this row and one with no interaction is in range.
        var mean = TreeShap.Interactions(step, Matrix(2, 0, 0), Matrix(2, 1, 1, 0, 0), cancellationToken: Token);
        Assert.Equal([new TreeShapPair(0, 1, double.MaxValue)], mean.RankPairs());

        // Here the interaction is three times the largest number.
        var steep = new RegressionTreeModel(2,
        [
            new(4, 0, 1, 0, 0.5), new(2, 0, 3, 1, 0.5), new(2, 0, 5, 1, 0.5),
            new(1, 0), new(1, double.MinValue), new(1, double.MinValue), new(1, double.MaxValue),
        ]);
        Assert.Equal(double.MaxValue / 2, TreeShap.Exact(steep, Matrix(2, 0, 0), Matrix(2, 1, 1), cancellationToken: Token).Values[0, 0]);
        Assert.Throws<OverflowException>(() => TreeShap.Interactions(steep, Matrix(2, 0, 0), Matrix(2, 1, 1), cancellationToken: Token));
    }

    [Fact]
    public void TheLimitsStopTheCallAtTheNextUnit()
    {
        // Two predictions read two and three nodes. The mixed walk reads all five.
        const int Visits = 10;
        var bytes = sizeof(double) * (1 + 4 + 1 + 2) + sizeof(int) * 2 + TreeShapWalk.WorkspaceBytes(2, 2)
            + PairTotals.WorkspaceBytes(2, 2, 2);
        var limits = new TreeShapLimits { MaxEvaluations = 2, MaxNodeVisits = Visits, MaxBytes = bytes };
        TreeShapInteractions Run(TreeShapLimits budget) =>
            TreeShap.Interactions(Both, Matrix(2, 0, 0), Matrix(2, 1, 1), limits: budget, cancellationToken: Token);
        Assert.Equal(Visits, Run(limits).NodeVisits);
        Assert.Throws<NotSupportedException>(() => Run(limits with { MaxNodeVisits = Visits - 1 }));
        Assert.Throws<NotSupportedException>(() => Run(limits with { MaxEvaluations = 1 }));
        Assert.Throws<NotSupportedException>(() => Run(limits with { MaxBytes = bytes - 1 }));
        Assert.Throws<ArgumentOutOfRangeException>("limits", () => Run(limits with { MaxNodeVisits = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>("limits", () => Run(limits with { MaxEvaluations = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>("limits", () => Run(limits with { MaxBytes = 0 }));
    }

    [Theory]
    [InlineData(3_000, 64L * 1024 * 1024)]
    [InlineData(50_000, long.MaxValue)]
    public void ATableThatIsTooLargeFailsBeforeAllocatingIt(int width, long bytes)
    {
        // The first table exceeds the default storage limit. The second has more cells than an array can hold.
        var model = new RegressionTreeModel(width, [new(2, 0, 1), new(1, 0), new(1, 1)]);
        var row = Matrix(width, new double[width]);
        var limits = new TreeShapLimits { MaxBytes = bytes };
        var start = GC.GetAllocatedBytesForCurrentThread();
        Assert.Throws<NotSupportedException>(() => TreeShap.Interactions(model, row, row, limits: limits, cancellationToken: Token));
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - start, 0, 100_000);

        // A few of the same inputs fit.
        Assert.Equal(2, TreeShap.Interactions(model, row, row, [width - 1, 0], limits, Token).Inputs.Length);
    }

    [Fact]
    public void CancellationStopsTheAdditionsForOneLongPath()
    {
        // Each return to the last split adds to a pair with each of the 1,023 columns above it.
        const int Depth = 1024;
        using var source = new CancellationTokenSource();
        var pairs = new PairTotals([.. Enumerable.Range(0, Depth)], Depth, Depth, source.Token);
        for (var column = 0; column < Depth - 1; column++)
        {
            pairs.Enter(column);
        }

        source.Cancel();
        var returns = 0;
        var error = Assert.Throws<OperationCanceledException>(() =>
        {
            for (; returns < 1000; returns++)
            {
                pairs.Enter(Depth - 1);
                pairs.Reach(new TreeShapWalk.Mean(1, 0));
                pairs.Turn(Depth - 1, Depth - 1);
                pairs.Reach(new TreeShapWalk.Mean(0, 0));
                pairs.Leave(Depth - 1, Depth - 1, Depth - 1, 1, 0);
            }
        });
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.InRange(returns, 1, 64);
        Assert.Throws<OperationCanceledException>(() => pairs.Write(0, 1, new double[Depth], new double[Depth * Depth]));
    }

    [Fact]
    public void InvalidRequestsFailWithoutAResult()
    {
        var row = Matrix(2, 0, 1);
        TreeShapInteractions Run(IRegressionModel model, params int[]? inputs) =>
            TreeShap.Interactions(model, row, row, inputs, cancellationToken: Token);
        Assert.Throws<ArgumentNullException>("model", () => Run(null!, null));
        Assert.Throws<ArgumentNullException>("reference", () => TreeShap.Interactions(Both, null!, row, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("rows", () => TreeShap.Interactions(Both, row, null!, cancellationToken: Token));
        Assert.Throws<ArgumentException>("inputs", () => Run(Both, []));
        Assert.Throws<ArgumentException>("inputs", () => Run(Both, 1, 1));
        Assert.Throws<ArgumentException>("inputs", () => Run(Both, 0, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>("inputs", () => Run(Both, 0, 2));
        Assert.Throws<ArgumentOutOfRangeException>("inputs", () => Run(Both, -1));
        Assert.Throws<ArgumentException>("rows", () => TreeShap.Interactions(Both, row, Matrix(3, 1, 2, 3), cancellationToken: Token));
        Assert.Throws<ArgumentException>("rows", () => TreeShap.Interactions(Both, row, Matrix(2, 1, double.PositiveInfinity), cancellationToken: Token));
        Assert.Throws<ArgumentException>("reference", () => TreeShap.Interactions(Both, Matrix(2), row, cancellationToken: Token));
        var line = Regressors.OrdinaryLeastSquares().Fit(Column(1, 2, 3), [2, 4, 6], cancellationToken: Token);
        Assert.Throws<NotSupportedException>(() => TreeShap.Interactions(line, Column(1), Column(2), cancellationToken: Token));
        var categories = TreeRegressors.RegressionTree(categories: new CategoryColumns([0], minRows: 1))
            .Fit(Column(0, 1, 2), [2, 4, 6], cancellationToken: Token);
        Assert.Throws<NotSupportedException>(() => TreeShap.Interactions(categories, Column(1), Column(2), cancellationToken: Token));
        using var source = new CancellationTokenSource();
        source.Cancel();
        Assert.Throws<OperationCanceledException>(() => TreeShap.Interactions(Both, row, row, cancellationToken: source.Token));

        var result = Run(Both, 1);
        Assert.Throws<ArgumentOutOfRangeException>("row", () => { result.GetValues(1, 0); });
        Assert.Throws<ArgumentOutOfRangeException>("row", () => { result.GetValues(-1, 0); });
        Assert.Throws<ArgumentOutOfRangeException>("input", () => { result.GetValues(0, 1); });
        Assert.Throws<ArgumentOutOfRangeException>("input", () => { result.GetValues(0, -1); });
    }

    [Fact]
    public void TheRankingAveragesSizesOverRowsAndKeepsTheOrderOfTies()
    {
        // Rows of the table: 2, then -4, for inputs 0 and 1. Input 3 forms two pairs of equal size with 0 and 2.
        var values = new double[2 * 16];
        void Set(int row, int i, int j, double cell) => values[row * 16 + i * 4 + j] = values[row * 16 + j * 4 + i] = cell;
        Set(0, 0, 1, 1);
        Set(1, 0, 1, -2);
        Set(0, 0, 3, 2);
        Set(1, 2, 3, -2);
        Set(0, 1, 1, 100);
        var result = new TreeShapInteractions(1.5, [1, 2], [7, 5, 0, 9], values, [0, 0], 3, 0);
        Assert.Equal([new(7, 5, 3), new(7, 9, 2), new(0, 9, 2), new(7, 0, 0), new(5, 0, 0), new(5, 9, 0)], result.RankPairs());

        var table = Assert.IsType<TableBlock>(Assert.Single(result.ToContent(new ContentOptions { MaxRows = 2 }).Blocks));
        Assert.Equal(["Input", "Other input", "Mean absolute interaction"], table.Columns.Select(column => column.Text.ToString()));
        Assert.Equal([["7", "5", "3"], ["7", "9", "2"]], table.Rows.Select(cells => cells.Select(cell => cell.ToString()).ToArray()));
        Assert.Equal(new OmittedRows(2, 4), table.Omitted);
        Assert.Contains("for 2 rows.", result.ToString(), StringComparison.Ordinal);
        Assert.Contains("for 1 row.", new TreeShapInteractions(0, [1], [4], [1], [0], 1, 0).ToString(), StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>("options", () => result.ToContent(null!));
    }

    [Fact]
    public void AShortTableShowsTheStartOfTheRankingAndTakesLittleStorage()
    {
        const int Width = 300;
        var random = new Philox(5);
        var values = new double[2 * Width * Width];
        for (var row = 0; row < 2; row++)
        {
            for (var i = 0; i < Width; i++)
            {
                for (var j = 0; j < i; j++)
                {
                    // Eight sizes for 44,850 pairs give many ties.
                    values[(row * Width + i) * Width + j] = values[(row * Width + j) * Width + i] = (int)(random.NextDouble() * 8) - 4;
                }
            }
        }

        var result = new TreeShapInteractions(0, [0, 0], [.. Enumerable.Range(0, Width)], values, [0, 0], 1, 0);
        var ranking = result.RankPairs();
        Assert.Equal(Width * (Width - 1) / 2, ranking.Count);
        var expected = Enumerable.Range(0, Width).SelectMany(i => Enumerable.Range(i + 1, Width - 1 - i)
            .Select(j => new TreeShapPair(i, j, Math.Abs(values[i * Width + j]) + Math.Abs(values[(Width + i) * Width + j]))));
        Assert.Equal(expected.OrderByDescending(pair => pair.MeanAbsolute), ranking);

        foreach (var shown in new[] { 1, 7, 2000 })
        {
            var options = new ContentOptions { MaxRows = shown };
            var table = Assert.IsType<TableBlock>(Assert.Single(result.ToContent(options).Blocks));
            Assert.Equal(ranking.Take(shown).Select(pair => $"{pair.First} {pair.Second}"), table.Rows.Select(cells => $"{cells[0]} {cells[1]}"));
            Assert.Equal(new OmittedRows(shown, ranking.Count - shown), table.Omitted);
        }

        // A list of every pair needs at least 16 bytes for each, or 717,600 in all.
        var one = new ContentOptions { MaxRows = 1 };
        var start = GC.GetAllocatedBytesForCurrentThread();
        result.ToContent(one);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - start, 0, 100_000);
    }

    // Lists every subset, as the definition does. The predictions come from the model and share no code with TreeShap.
    private static double CheckEveryCell(IRegressionModel model, Tensor<double> reference, Tensor<double> rows)
    {
        var result = TreeShap.Interactions(model, reference, rows, cancellationToken: Token);
        var width = model.FeatureCount;
        var count = (int)reference.Lengths[0];
        double largest = 0;
        double error = 0;
        for (var row = 0; row < rows.Lengths[0]; row++)
        {
            // Bit i of a subset says that input i comes from the query.
            var means = new double[1 << width];
            for (var subset = 0; subset < means.Length; subset++)
            {
                var mixed = new double[count * width];
                for (var i = 0; i < mixed.Length; i++)
                {
                    mixed[i] = (subset >> (i % width) & 1) != 0 ? rows[row, i % width] : reference[i / width, i % width];
                }

                means[subset] = model.Predict(Matrix(width, mixed)).Average();
            }

            for (var i = 0; i < width; i++)
            {
                double rest = 0;
                for (var subset = 0; subset < means.Length; subset++)
                {
                    if ((subset >> i & 1) == 0)
                    {
                        rest += Weight(subset, width) * (means[subset | 1 << i] - means[subset]);
                    }
                }

                for (var j = 0; j < width; j++)
                {
                    if (j == i)
                    {
                        continue;
                    }

                    double cell = 0;
                    var pair = 1 << i | 1 << j;
                    for (var subset = 0; subset < means.Length; subset++)
                    {
                        if ((subset & pair) == 0)
                        {
                            cell += Weight(subset, width - 1) / 2
                                * (means[subset | pair] - means[subset | 1 << i] - means[subset | 1 << j] + means[subset]);
                        }
                    }

                    rest -= cell;
                    Assert.Equal(cell, result.Values[row, i, j], Tolerance);
                    error = Math.Max(error, Math.Abs(cell - result.Values[row, i, j]));
                    largest = Math.Max(largest, Math.Abs(cell));
                }

                Assert.Equal(rest, result.Values[row, i, i], Tolerance);
                error = Math.Max(error, Math.Abs(rest - result.Values[row, i, i]));
            }
        }

        TestContext.Current.TestOutputHelper?.WriteLine($"Largest interaction {largest:E3}, largest difference {error:E3}");
        return largest;

        // The share of all orders of the players in which exactly this subset comes before a given player.
        static double Weight(int subset, int players)
        {
            var before = BitOperations.PopCount((uint)subset);
            double choices = 1;
            for (var i = 1; i <= before; i++)
            {
                choices = choices * (players - i) / i;
            }

            return 1 / (players * choices);
        }
    }

    // Splits on the given inputs in turn, from the root down. With two, the predictions are for the values 00, 01, 10 and
    // 11, where the first digit is the input at the root.
    internal static RegressionTreeModel Complete(int[] order, params double[] predictions)
    {
        var first = predictions.Length - 1;
        var nodes = new TreeNode[2 * predictions.Length - 1];
        for (var i = 0; i < nodes.Length; i++)
        {
            nodes[i] = i < first ? new TreeNode(2, 0, 2 * i + 1, order[BitOperations.Log2((uint)i + 1)], 0.5)
                : new TreeNode(1, predictions[i - first]);
        }

        return new RegressionTreeModel(order.Length, nodes);
    }

    // Every split has the constant leaf on the left. The last leaf needs every input.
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

    private static Tensor<double> Matrix(int width, params double[] values) =>
        Tensor.Create(values, [values.Length / width, width]);
}
