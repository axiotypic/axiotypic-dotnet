// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>Builds a tree of clusters by successively merging pairs of groups.</summary>
/// <remarks>
/// Start with each observation in its own cluster. The distance metric compares individual observations. The
/// linkage method defines how to compare whole clusters. For example, single linkage uses the closest pair across
/// two clusters, while complete linkage uses the farthest. Cut the resulting <see cref="Dendrogram"/> to assign a
/// group to each observation.
/// The algorithm follows a chain of nearest neighbors and stores one distance per pair of observations.
/// Each row is one observation. Distances must be finite and nonnegative. Time and space are quadratic
/// in the number of observations, and <c>Fit</c> also takes time in proportion to the number of columns to compute the
/// distances. On ties the previous neighbor in the chain is preferred, then the lowest active slot. The merged cluster
/// keeps the higher slot.
/// </remarks>
/// <example>
/// <code>
/// using System.Numerics.Tensors;
/// using Axiotypic.Statistics;
///
/// double[] data = [1, 2, 10];
/// var rows = new ReadOnlyTensorSpan&lt;double&gt;(data, [3, 1]);
/// var tree = HierarchicalClustering.Fit(rows, LinkageMethod.Single);
/// int[] labels = tree.CutByDistance(2);
/// </code>
/// The first two rows share a label because their distance is 1. The last row is at least 8 units from either of
/// them and stays in a cluster of its own.
/// </example>
public static class HierarchicalClustering
{
    // At most 2 MiB of distances per copy or validation check.
    private const int ChunkLength = 262_144;

    /// <summary>Clusters at least two rows. Ward linkage requires the Euclidean metric.</summary>
    /// <exception cref="NumericsArgumentException">The input is not a matrix with at least two rows and one
    /// column, a distance is negative or nonfinite, or Ward linkage has another metric.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The method or metric is not a named one.</exception>
    /// <exception cref="OverflowException">There are more than 65,536 rows, or a Ward distance is outside the range of a
    /// double.</exception>
#pragma warning disable RS0027 // Keep the shipped defaults. The new overload requires four arguments.
    public static Dendrogram Fit<T>(in ReadOnlyTensorSpan<T> observations,
        LinkageMethod method = LinkageMethod.Single, DistanceMetric metric = DistanceMetric.Euclidean)
        where T : struct, INumberBase<T> => Fit(observations, method, metric, CancellationToken.None);
#pragma warning restore RS0027

    /// <summary>Clusters at least two rows, checking for cancellation while computing distances and merging
    /// clusters. Ward linkage requires the Euclidean metric.</summary>
    /// <exception cref="NumericsArgumentException">The input is not a matrix with at least two rows and one
    /// column, a distance is negative or nonfinite, or Ward linkage has another metric.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The method or metric is not a named one.</exception>
    /// <exception cref="OverflowException">There are more than 65,536 rows, or a Ward distance is outside the range of a
    /// double.</exception>
    /// <exception cref="OperationCanceledException">The caller requested cancellation. No partial tree is
    /// returned.</exception>
    public static Dendrogram Fit<T>(in ReadOnlyTensorSpan<T> observations,
        LinkageMethod method, DistanceMetric metric, CancellationToken cancellationToken)
        where T : struct, INumberBase<T> => FitCore(observations, method, metric, new(cancellationToken));

    internal static Dendrogram FitCore<T>(in ReadOnlyTensorSpan<T> observations,
        LinkageMethod method, DistanceMetric metric, ClusteringCancellation cancellation)
        where T : struct, INumberBase<T>
    {
        ValidateMethod(method);
        if (method == LinkageMethod.Ward && metric != DistanceMetric.Euclidean)
        {
            Distances.ValidateMetric(metric);
            throw new NumericsArgumentException("Ward linkage requires Euclidean distances.", nameof(metric));
        }

        var distances = Distances.Pairwise(observations, metric, cancellation);
        return Build(distances, (int)observations.Lengths[0], method, nameof(observations), cancellation);
    }

    /// <summary>Clusters a copy of a condensed distance vector. For Ward linkage supply observations to Fit.</summary>
    /// <exception cref="NumericsArgumentException">There are no distances, the length is not a number of pairs, a
    /// distance is negative or not finite, or the method is Ward linkage.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The method is not a named one.</exception>
#pragma warning disable RS0027 // Keep the shipped default. The new overload requires three arguments.
    public static Dendrogram FromDistances(ReadOnlySpan<double> distances, LinkageMethod method = LinkageMethod.Single)
        => FromDistances(distances, method, CancellationToken.None);
#pragma warning restore RS0027

    /// <summary>Clusters a private copy, checking for cancellation while copying and validating distances and
    /// merging clusters. For Ward linkage supply observations to Fit.</summary>
    /// <exception cref="NumericsArgumentException">There are no distances, the length is not a number of pairs, a
    /// distance is negative or not finite, or the method is Ward linkage.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The method is not a named one.</exception>
    /// <exception cref="OperationCanceledException">The caller requested cancellation. No partial tree is
    /// returned.</exception>
    public static Dendrogram FromDistances(ReadOnlySpan<double> distances, LinkageMethod method,
        CancellationToken cancellationToken) => FromDistancesCore(distances, method, new(cancellationToken));

    internal static Dendrogram FromDistancesCore(ReadOnlySpan<double> distances, LinkageMethod method,
        ClusteringCancellation cancellation)
    {
        ValidateMethod(method);
        if (method == LinkageMethod.Ward)
        {
            throw new NumericsArgumentException("Ward linkage requires the original observations.", nameof(method));
        }

        cancellation.ThrowIfCancellationRequested();
        var rows = Distances.RowCount(distances, nameof(distances));
        var copy = new double[distances.Length];
        for (var start = 0; start < copy.Length;)
        {
            cancellation.Start(ClusteringStep.Copy);
            var count = Math.Min(ChunkLength, copy.Length - start);
            distances.Slice(start, count).CopyTo(copy.AsSpan(start));
            start += count;
        }

        return Build(copy, rows, method, nameof(distances), cancellation);
    }

    private static void ValidateMethod(LinkageMethod method)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)method, (uint)LinkageMethod.Ward, nameof(method));
    }

    // Updates the distances in place. Errors name the public argument that they came from.
    private static Dendrogram Build(double[] distances, int n, LinkageMethod method, string name,
        ClusteringCancellation cancellation)
    {
        if (n < 2)
        {
            throw new NumericsArgumentException("At least two observations are required.", name);
        }

        for (var start = 0; start < distances.Length;)
        {
            cancellation.Start(ClusteringStep.Validate);
            var count = Math.Min(ChunkLength, distances.Length - start);
            foreach (var distance in distances.AsSpan(start, count))
            {
                if (!double.IsFinite(distance) || distance < 0)
                {
                    throw new NumericsArgumentException("Clustering requires finite nonnegative distances.", name);
                }
            }

            start += count;
        }

        cancellation.ThrowIfCancellationRequested();
        // The distance between slots i < j is at offsets[i] + j.
        var offsets = new int[n];
        // The slots of the clusters that remain. They stay in ascending order, so that the lowest one wins a tie.
        var slots = new int[n];
        for (var i = 0; i < n; i++)
        {
            offsets[i] = (int)((long)i * (2 * n - i - 1) / 2) - i - 1;
            slots[i] = i;
        }

        var sizes = new int[n];
        Array.Fill(sizes, 1);
        var chain = new int[n];
        var length = 0;
        var joins = new (ClusterMerge Merge, int Step)[n - 1];
        for (var step = 0; step < joins.Length; step++)
        {
            cancellation.Start(ClusteringStep.Merge);
            var active = slots.AsSpan(0, n - step);
            if (length == 0)
            {
                chain[length++] = active[0];
            }

            // Extend until the last two clusters are mutual nearest neighbors. Keeping the prefix
            // avoids rediscovering the whole chain after each merge.
            int a, b;
            double height;
            var scans = 0;
            while (true)
            {
                a = chain[length - 1];
                b = length > 1 ? chain[length - 2] : -1;
                height = b < 0 ? double.PositiveInfinity : distances[Index(offsets, a, b)];
                foreach (var k in active)
                {
                    if (k == a)
                    {
                        continue;
                    }

                    var candidate = distances[Index(offsets, a, k)];
                    if (candidate < height)
                    {
                        b = k;
                        height = candidate;
                    }
                }

                if (length > 1 && b == chain[length - 2])
                {
                    length -= 2;
                    break;
                }

                chain[length++] = b;
                // Even the first merge can require one full scan per observation.
                if (++scans % 32 == 0)
                {
                    cancellation.Start(ClusteringStep.ContinueSearch);
                }
            }

            if (a > b)
            {
                (a, b) = (b, a);
            }

            foreach (var k in active)
            {
                if (k == a || k == b)
                {
                    continue;
                }

                var target = Index(offsets, b, k);
                distances[target] = Update(method, distances[Index(offsets, a, k)], distances[target],
                    height, sizes[a], sizes[b], sizes[k]);
            }

            sizes[b] += sizes[a];
            var position = active.BinarySearch(a);
            active[(position + 1)..].CopyTo(active[position..]);
            joins[step] = (new ClusterMerge(a, b, height, sizes[b]), step);
        }

        cancellation.Start(ClusteringStep.Order);
        // Independent pairs can be discovered out of height order. Break ties by discovery order so
        // a parent always follows its children, then replace slot numbers by linkage node identifiers.
        Array.Sort(joins, static (x, y) =>
        {
            var comparison = x.Merge.Distance.CompareTo(y.Merge.Distance);
            return comparison != 0 ? comparison : x.Step.CompareTo(y.Step);
        });

        var nodes = new int[n];
        for (var i = 0; i < n; i++)
        {
            nodes[i] = i;
        }

        var merges = new ClusterMerge[n - 1];
        for (var i = 0; i < merges.Length; i++)
        {
            var merge = joins[i].Merge;
            var left = nodes[merge.Left];
            var right = nodes[merge.Right];
            merges[i] = merge with { Left = Math.Min(left, right), Right = Math.Max(left, right) };
            nodes[merge.Right] = n + i;
        }

        var tree = new Dendrogram(merges);
        cancellation.ThrowIfCancellationRequested();
        return tree;
    }

    private static int Index(int[] offsets, int a, int b) => a < b ? offsets[a] + b : offsets[b] + a;

    private static double Update(LinkageMethod method, double x, double y, double height, int a, int b, int k)
    {
        switch (method)
        {
            case LinkageMethod.Single:
                return Math.Min(x, y);
            case LinkageMethod.Complete:
                return Math.Max(x, y);
            // Interpolate to avoid overflow in the sum. Fuse the multiply and add so the
            // weighted difference cannot underflow to zero before it is added to x.
            case LinkageMethod.Average:
                return Math.FusedMultiplyAdd(y - x, (double)b / (a + b), x);
            case LinkageMethod.Weighted:
                return Math.FusedMultiplyAdd(y - x, 0.5, x);
            default:
                // Ward's update is homogeneous. Scale first so squaring cannot overflow or underflow.
                var scale = Math.Max(x, y);
                if (scale == 0)
                {
                    return 0;
                }

                var u = x / scale;
                var v = y / scale;
                var w = height / scale;
                var sum = (a + k) * u * u + (b + k) * v * v - k * w * w;
                var distance = scale * Math.Sqrt(sum / (a + b + k));
                if (!double.IsFinite(distance))
                {
                    throw new OverflowException("The Ward linkage distance exceeds the range of double.");
                }

                // The merged clusters were mutual nearest neighbors, so the exact distance is at least min(x, y).
                // Rounding can take it lower, even below the height of cluster k, and a parent would then sort
                // before its child.
                return Math.Max(Math.Min(x, y), distance);
        }
    }
}

internal enum ClusteringStep { PrepareRow, DistanceBlock, LeftRows, Copy, Validate, Merge, ContinueSearch, Order }

// The optional observer lets a test request cancellation just after a check, on the thread doing the work.
internal readonly struct ClusteringCancellation(CancellationToken token, Action<ClusteringStep>? started = null)
{
    internal void ThrowIfCancellationRequested() => token.ThrowIfCancellationRequested();

    internal void Start(ClusteringStep step)
    {
        token.ThrowIfCancellationRequested();
        started?.Invoke(step);
    }
}
