// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

public sealed class HierarchicalClusteringTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void EqualHeightsAreDeterministicAndCountCutsKeepTiesTogether()
    {
        int[] data = [0, 1, 10, 11];
        var observations = new ReadOnlyTensorSpan<int>(data, [4, 1]);
        foreach (var method in Enum.GetValues<LinkageMethod>())
        {
            var tree = HierarchicalClustering.Fit(observations, method);
            Assert.True(tree.Merges.SequenceEqual(HierarchicalClustering.Fit(observations, method).Merges));
            Assert.Equal(new ClusterMerge(0, 1, 1, 2), tree.Merges[0]);
            Assert.Equal(new ClusterMerge(2, 3, 1, 2), tree.Merges[1]);
            Assert.Equal<int[]>([0, 1, 2, 3], tree.Leaves.ToArray());
            Assert.Equal<int[]>([0, 0, 1, 1], tree.CutByDistance(1));
            Assert.Equal(tree.CutByDistance(1), tree.CutByCount(3));
            Assert.Equal(tree.CutByCount(2), tree.CutByCount(3));
            Assert.Equal<int[]>([0, 1, 2, 3], tree.CutByDistance(double.BitDecrement(1)));
            Assert.Equal<int[]>([0, 0, 0, 0], tree.CutByDistance(double.PositiveInfinity));
        }
    }

    [Fact]
    public void EqualDistancesJoinTheLowestSlotsFirst()
    {
        // Rows 0 and 1 join in slot 1, which is then the lowest, so it takes row 2 next, and so on.
        foreach (var method in Enum.GetValues<LinkageMethod>().Where(method => method != LinkageMethod.Ward))
        {
            var distances = new double[Distances.CondensedLength(5)];
            Array.Fill(distances, 3);
            var tree = HierarchicalClustering.FromDistances(distances, method, Token);
            Assert.Equal([new(0, 1, 3, 2), new(2, 5, 3, 3), new(3, 6, 3, 4), new(4, 7, 3, 5)], tree.Merges.ToArray());
        }
    }

    [Theory]
    [InlineData(LinkageMethod.Single)]
    [InlineData(LinkageMethod.Complete)]
    [InlineData(LinkageMethod.Average)]
    [InlineData(LinkageMethod.Weighted)]
    [InlineData(LinkageMethod.Ward)]
    public void TiesPreferThePreviousNeighborAndThenTheLowestSlot(LinkageMethod method)
    {
        // Points on a small grid have many equal distances, and some points coincide.
        var rng = new Pcg64Dxsm(6071);
        for (var n = 2; n <= 40; n++)
        {
            var points = new double[2 * n];
            foreach (ref var coordinate in points.AsSpan())
            {
                coordinate = Math.Floor(4 * rng.NextDouble());
            }

            var observations = new ReadOnlyTensorSpan<double>(points, [n, 2]);
            var square = new double[n * n];
            Distances.ToSquare(Distances.Pairwise(observations), square);
            Assert.Equal(JoinWithSquareMatrix(square, n, method),
                HierarchicalClustering.Fit(observations, method).Merges.ToArray());
        }
    }

    // The documented method with every distance stored twice, and a size of zero for a slot that is no longer in use.
    private static ClusterMerge[] JoinWithSquareMatrix(double[] square, int n, LinkageMethod method)
    {
        var sizes = Enumerable.Repeat(1, n).ToArray();
        var chain = new Stack<int>();
        var joins = new List<ClusterMerge>();
        while (joins.Count < n - 1)
        {
            if (chain.Count == 0)
            {
                chain.Push(Array.FindIndex(sizes, size => size > 0));
            }

            var a = chain.Pop();
            var previous = chain.TryPeek(out var top) ? top : -1;
            var nearest = previous;
            for (var k = 0; k < n; k++)
            {
                if (sizes[k] > 0 && k != a && (nearest < 0 || square[a * n + k] < square[a * n + nearest]))
                {
                    nearest = k;
                }
            }

            if (nearest != previous)
            {
                chain.Push(a);
                chain.Push(nearest);
                continue;
            }

            chain.Pop();
            var (low, high) = (Math.Min(a, nearest), Math.Max(a, nearest));
            var height = square[low * n + high];
            for (var k = 0; k < n; k++)
            {
                if (sizes[k] > 0 && k != low && k != high)
                {
                    square[high * n + k] = square[k * n + high] = Join(method, square[low * n + k],
                        square[high * n + k], height, sizes[low], sizes[high], sizes[k]);
                }
            }

            sizes[high] += sizes[low];
            sizes[low] = 0;
            joins.Add(new ClusterMerge(low, high, height, sizes[high]));
        }

        // Number the clusters in order of height, and those of equal height in the order they were found.
        var nodes = Enumerable.Range(0, n).ToArray();
        var next = n;
        return [.. joins.OrderBy(join => join.Distance).Select(join =>
        {
            var (left, right) = (nodes[join.Left], nodes[join.Right]);
            nodes[join.Right] = next++;
            return join with { Left = Math.Min(left, right), Right = Math.Max(left, right) };
        })];
    }

    // Rounds as the library does, so that the same distances tie.
    private static double Join(LinkageMethod method, double x, double y, double height, int a, int b, int k)
    {
        switch (method)
        {
            case LinkageMethod.Single:
                return Math.Min(x, y);
            case LinkageMethod.Complete:
                return Math.Max(x, y);
            case LinkageMethod.Average:
                return Math.FusedMultiplyAdd(y - x, (double)b / (a + b), x);
            case LinkageMethod.Weighted:
                return Math.FusedMultiplyAdd(y - x, 0.5, x);
            default:
                var scale = Math.Max(x, y);
                var (u, v, w) = (x / scale, y / scale, height / scale);
                var sum = (a + k) * u * u + (b + k) * v * v - k * w * w;
                return scale == 0 ? 0 : Math.Max(Math.Min(x, y), scale * Math.Sqrt(sum / (a + b + k)));
        }
    }

    [Fact]
    public void CoincidentPointsAndDeepChainsUseEveryLeafOnce()
    {
        const int n = 1024;
        var matrix = new ReadOnlyTensorSpan<float>(new float[n], [n, 1]);
        var tree = HierarchicalClustering.Fit(matrix);
        Assert.Equal(n - 1, tree.Merges.Length);
        for (var i = 0; i < tree.Merges.Length; i++)
        {
            Assert.Equal(i + 2, tree.Merges[i].Count);
            Assert.Equal(0, tree.Merges[i].Distance);
        }

        Assert.Equal(Enumerable.Range(0, n), tree.Leaves.ToArray().Order());
        Assert.Equal(new int[n], tree.CutByDistance(0));
        Assert.Equal(new int[n], tree.CutByCount(n - 1));
        Assert.Equal(Enumerable.Range(0, n), tree.CutByCount(n).Order());
        Assert.Equal(tree.CutByDistance(-1), tree.CutByCount(n + 1));
    }

    [Fact]
    public void DiscoveryOrderDoesNotChangeNodeNumbering()
    {
        // The first chain joins 0 and 1. The closer, disjoint pair must appear first.
        double[] distances = [4, 20, 21, 16, 17, 1];
        var tree = HierarchicalClustering.FromDistances(distances, LinkageMethod.Complete, Token);
        Array.Clear(distances);
        Assert.Equal(new ClusterMerge(2, 3, 1, 2), tree.Merges[0]);
        Assert.Equal(new ClusterMerge(0, 1, 4, 2), tree.Merges[1]);
        Assert.Equal(new ClusterMerge(4, 5, 21, 4), tree.Merges[2]);
        Assert.Equal<int[]>([2, 3, 0, 1], tree.Leaves.ToArray());
        Assert.Equal<int[]>([1, 1, 0, 0], tree.CutByCount(2));
        Assert.Equal<int[]>([1, 2, 0, 0], tree.CutByDistance(1));
    }

    [Theory]
    [InlineData(1e-300)]
    [InlineData(1e250)]
    public void WardAvoidsIntermediateSquareOverflowAndUnderflow(double scale)
    {
        double[] values = [0, scale, 4 * scale];
        var tree = HierarchicalClustering.Fit(new ReadOnlyTensorSpan<double>(values, [3, 1]), LinkageMethod.Ward);
        Assert.Equal(1, tree.Merges[0].Distance / scale, 1e-14);
        Assert.Equal(7 / Math.Sqrt(3), tree.Merges[1].Distance / scale, 1e-14);
    }

    [Fact]
    public void WardReportsAnUnrepresentableMerge()
    {
        double[] values = [0, 0, double.MaxValue];
        Assert.Throws<OverflowException>(() => HierarchicalClustering.Fit(
            new ReadOnlyTensorSpan<double>(values, [3, 1]), LinkageMethod.Ward));
    }

    [Fact]
    public void WardKeepsParentsAboveTheirChildrenWhenRowsAreNearlyEquidistant()
    {
        // The rows are unit vectors, longer by a few rounding steps. Every distance is within a few steps of √2, so
        // the order of the merges depends on how the linkage distances round.
        int[] steps =
        [
            10, 13, 15, 12, 14, 9, 12, 1, 0, 15, 14, 12, 1, 6, 13, 12, 3, 3, 12, 12, 15, 4, 13, 5, 13, 15, 5, 4,
        ];
        var n = steps.Length;
        var rows = new double[n * n];
        for (var i = 0; i < n; i++)
        {
            rows[i * n + i] = 1 + steps[i] * Math.ScaleB(1, -52);
        }

        var tree = HierarchicalClustering.Fit(new ReadOnlyTensorSpan<double>(rows, [n, n]), LinkageMethod.Ward);
        var counts = new int[2 * n - 1];
        Array.Fill(counts, 1, 0, n);
        var children = new List<int>();
        for (var i = 0; i < tree.Merges.Length; i++)
        {
            var merge = tree.Merges[i];
            Assert.InRange(merge.Right, merge.Left + 1, n + i - 1);
            Assert.Equal(counts[merge.Left] + counts[merge.Right], merge.Count);
            Assert.True(i == 0 || merge.Distance >= tree.Merges[i - 1].Distance);
            counts[n + i] = merge.Count;
            children.AddRange([merge.Left, merge.Right]);
        }

        // Every node but the root has one parent.
        Assert.Equal(Enumerable.Range(0, 2 * n - 2), children.Order());
        Assert.Equal(Enumerable.Range(0, n), tree.Leaves.ToArray().Order());
    }

    [Theory]
    [InlineData(LinkageMethod.Average)]
    [InlineData(LinkageMethod.Weighted)]
    public void SubnormalDistancesDoNotCreateATieAtTheCut(LinkageMethod method)
    {
        const double e = double.Epsilon;
        var tree = HierarchicalClustering.FromDistances([e, e, 2 * e], method, Token);

        // The exact second height is 1.5 times epsilon, which rounds to the even multiple.
        Assert.Equal(e, tree.Merges[0].Distance);
        Assert.Equal(2 * e, tree.Merges[1].Distance);
        Assert.Equal<int[]>([1, 1, 0], tree.CutByCount(2));
        Assert.Equal<int[]>([1, 1, 0], tree.CutByDistance(e));
    }

    [Fact]
    public void AverageAndWeightedStayFiniteNearTheDoubleLimit()
    {
        foreach (var method in new[] { LinkageMethod.Average, LinkageMethod.Weighted })
        {
            var tree = HierarchicalClustering.FromDistances([1, double.MaxValue, double.MaxValue], method, Token);
            Assert.Equal(double.MaxValue, tree.Merges[1].Distance);
        }
    }

    [Fact]
    public void InvalidLinkageInputsAndCutsAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>("metric", () => HierarchicalClustering.Fit(
            new ReadOnlyTensorSpan<int>([0, 1], [2, 1]), LinkageMethod.Ward, (DistanceMetric)(-1)));
        Assert.Throws<NumericsArgumentException>(() => HierarchicalClustering.Fit(
            new ReadOnlyTensorSpan<int>([0, 1], [2, 1]), LinkageMethod.Ward, DistanceMetric.SquaredEuclidean));
        Assert.Throws<NumericsArgumentException>(() =>
            HierarchicalClustering.FromDistances([1], LinkageMethod.Ward, Token));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            HierarchicalClustering.FromDistances([1], (LinkageMethod)99, Token));
        Assert.Throws<NumericsArgumentException>("distances", () =>
            HierarchicalClustering.FromDistances([], LinkageMethod.Single, Token));
        Assert.Throws<NumericsArgumentException>("distances", () =>
            HierarchicalClustering.FromDistances([1, 2], LinkageMethod.Single, Token));
        Assert.Throws<NumericsArgumentException>("observations", () =>
            HierarchicalClustering.Fit(new ReadOnlyTensorSpan<int>([1], [1, 1])));
        Assert.Throws<NumericsArgumentException>("observations", () => HierarchicalClustering.Fit(
            new ReadOnlyTensorSpan<NaInt<int>>([NaInt<int>.Na, 1], [2, 1])));
        Assert.Throws<NumericsArgumentException>("observations", () => HierarchicalClustering.Fit(
            new ReadOnlyTensorSpan<int>([0, 0, 1, 2], [2, 2]), metric: DistanceMetric.Cosine));
        foreach (var distance in new[] { -1.0, double.NegativeInfinity, double.PositiveInfinity, double.NaN })
        {
            Assert.Throws<NumericsArgumentException>("distances", () =>
                HierarchicalClustering.FromDistances([1, 2, distance], LinkageMethod.Single, Token));
        }

        var tree = HierarchicalClustering.FromDistances([0], LinkageMethod.Single, Token);
        Assert.Throws<ArgumentOutOfRangeException>(() => tree.CutByDistance(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => tree.CutByCount(0));
    }
}
