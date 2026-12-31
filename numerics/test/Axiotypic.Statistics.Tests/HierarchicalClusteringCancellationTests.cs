// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public sealed class HierarchicalClusteringCancellationTests
{
    [Fact]
    public void PreCanceledCallsKeepTheTokenAndDoNotStartDistanceWork()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var token = source.Token;
        double[] data = [3, 4, 9];
        var error = Assert.Throws<OperationCanceledException>(() => HierarchicalClustering.Fit(
            new ReadOnlyTensorSpan<double>(data, [3, 1]), LinkageMethod.Ward, DistanceMetric.Euclidean, token));
        Assert.Equal(token, error.CancellationToken);
        error = Assert.Throws<OperationCanceledException>(() =>
            HierarchicalClustering.FromDistances(data, LinkageMethod.Single, token));
        Assert.Equal(token, error.CancellationToken);
        Assert.Equal<double[]>([3, 4, 9], data);
    }

    [Theory]
    [InlineData(DistanceMetric.Euclidean)]
    [InlineData(DistanceMetric.SquaredEuclidean)]
    [InlineData(DistanceMetric.Manhattan)]
    [InlineData(DistanceMetric.Chebyshev)]
    [InlineData(DistanceMetric.Cosine)]
    [InlineData(DistanceMetric.Correlation)]
    public void DistanceWorkStopsWithinAndBetweenBlocks(DistanceMetric metric)
    {
        const int rows = 512;
        var data = Enumerable.Range(1, rows * 3).Select(i => (double)(i % 19)).ToArray();
        var saved = data.ToArray();
        Dendrogram Run(ClusteringCancellation cancellation) =>
            HierarchicalClustering.FitCore(new ReadOnlyTensorSpan<double>(data, [rows, 3]),
                LinkageMethod.Average, metric, cancellation);

        if (metric is DistanceMetric.Cosine or DistanceMetric.Correlation)
        {
            StopsAt(Run, ClusteringStep.PrepareRow);
        }

        StopsAt(Run, ClusteringStep.DistanceBlock);
        if (Vector.IsHardwareAccelerated)
        {
            StopsAt(Run, ClusteringStep.LeftRows);
        }

        Assert.Equal(saved, data);
        var input = new ReadOnlyTensorSpan<double>(data, [rows, 3]);
        var distances = Distances.Pairwise(input, metric);
        var expected = HierarchicalClustering.FromDistances(distances, LinkageMethod.Average,
            TestContext.Current.CancellationToken);
        var actual = HierarchicalClustering.Fit(input, method: LinkageMethod.Average, metric: metric,
            cancellationToken: TestContext.Current.CancellationToken);
        AssertSameTree(expected, actual);
    }

    [Fact]
    public void ScalarPairsAlsoStopDuringConstruction()
    {
        // Long integers cannot use the vector lanes. The first row spans more than one block.
        var data = Enumerable.Range(0, 300).Select(i => long.MaxValue - i).ToArray();
        StopsAt(c => HierarchicalClustering.FitCore(new ReadOnlyTensorSpan<long>(data, [300, 1]),
            LinkageMethod.Complete, DistanceMetric.Manhattan, c), ClusteringStep.DistanceBlock);

        // Too few pairs for vector lanes, even after preparing rows for the angle.
        StopsAt(c => HierarchicalClustering.FitCore(new ReadOnlyTensorSpan<double>([1, 2, 3, 1, 2, 4], [3, 2]),
            LinkageMethod.Average, DistanceMetric.Cosine, c), ClusteringStep.DistanceBlock);
    }

    [Fact]
    public void AnInvalidNumberOfDistancesIsRejectedBeforeCopying()
    {
        var steps = new List<ClusteringStep>();
        var cancellation = new ClusteringCancellation(TestContext.Current.CancellationToken, steps.Add);
        Assert.Throws<NumericsArgumentException>("distances", () =>
            HierarchicalClustering.FromDistancesCore([1, 2], LinkageMethod.Single, cancellation));
        Assert.Empty(steps);
    }

    [Fact]
    public void CopyAndValidationStopBeforeTheNextChunk()
    {
        var distances = new double[Distances.CondensedLength(730)];
        // Reaching the second validation chunk would throw a different exception.
        distances[262_144] = -1;
        var saved = distances.ToArray();
        Dendrogram Run(ClusteringCancellation cancellation) =>
            HierarchicalClustering.FromDistancesCore(distances, LinkageMethod.Single, cancellation);
        StopsAt(Run, ClusteringStep.Copy);
        StopsAt(Run, ClusteringStep.Validate);
        Assert.Equal(saved, distances);
        Assert.Throws<NumericsArgumentException>("distances", () =>
            HierarchicalClustering.FromDistances(distances, default, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ALongSearchStopsBeforeTheFirstMergeAndTheInputCanBeReused()
    {
        // The gaps decrease from 96 to 1. The chain visits all 97 rows before finding a mutual pair.
        const int n = 97;
        var data = Enumerable.Range(0, n).Select(i => i * (2 * n - i - 1) / 2).ToArray();
        var rows = new ReadOnlyTensorSpan<int>(data, [n, 1]);
        var distances = Distances.Pairwise(rows);
        var saved = distances.ToArray();
        Dendrogram Run(ClusteringCancellation cancellation) =>
            HierarchicalClustering.FromDistancesCore(distances, LinkageMethod.Single, cancellation);
        StopsAt(Run, ClusteringStep.ContinueSearch);
        StopsAt(Run, ClusteringStep.Merge);
        StopsAt(Run, ClusteringStep.Order);
        Assert.Equal(saved, distances);

        var steps = new List<ClusteringStep>();
        var token = TestContext.Current.CancellationToken;
        var tree = Run(new(token, steps.Add));
        Assert.Equal(3, steps.SkipWhile(s => s != ClusteringStep.Merge).Skip(1)
            .TakeWhile(s => s == ClusteringStep.ContinueSearch).Count());
        AssertSameTree(HierarchicalClustering.Fit(rows, default, default), tree);
        Func<ReadOnlySpan<double>, LinkageMethod, Dendrogram> original = HierarchicalClustering.FromDistances;
        AssertSameTree(original(distances, default), tree);
        AssertSameTree(tree, HierarchicalClustering.FromDistances(distances, method: default, cancellationToken: token));
        Assert.Equal(saved, distances);
    }

    [Fact]
    public void WardStillRequiresOriginalEuclideanObservations()
    {
        var token = TestContext.Current.CancellationToken;
        Assert.Throws<NumericsArgumentException>("method", () =>
            HierarchicalClustering.FromDistances([1], LinkageMethod.Ward, token));
        Assert.Throws<NumericsArgumentException>("metric", () => HierarchicalClustering.Fit(
            new ReadOnlyTensorSpan<int>([0, 1], [2, 1]), LinkageMethod.Ward, DistanceMetric.Manhattan, token));
    }

    private static void StopsAt(Func<ClusteringCancellation, Dendrogram> run, ClusteringStep target)
    {
        using var source = new CancellationTokenSource();
        var steps = new List<ClusteringStep>();
        var error = Assert.Throws<OperationCanceledException>(() => run(new(source.Token, step =>
        {
            steps.Add(step);
            if (step == target)
            {
                source.Cancel();
            }
        })));
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Equal(target, steps[^1]);
        Assert.Single(steps, step => step == target);
    }

    private static void AssertSameTree(Dendrogram expected, Dendrogram actual)
    {
        Assert.True(expected.Merges.SequenceEqual(actual.Merges));
        Assert.True(expected.Leaves.SequenceEqual(actual.Leaves));
    }
}
