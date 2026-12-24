// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

/// <summary>
/// Builds an agglomerative hierarchy using a nearest-neighbor chain and a condensed distance matrix.
/// </summary>
/// <remarks>
/// Each row is one observation. Distances must be finite and nonnegative. Time and space are quadratic
/// in the number of observations, and <c>Fit</c> also takes time in proportion to the number of columns to compute the
/// distances. On ties the previous neighbor in the chain is preferred, then the lowest active slot. The merged cluster
/// keeps the higher slot.
/// </remarks>
public static class HierarchicalClustering
{
    /// <summary>Clusters at least two rows. Ward linkage requires the Euclidean metric.</summary>
    /// <exception cref="NumericsArgumentException">There are fewer than two rows, a distance is not finite, or Ward
    /// linkage has another metric.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The method or metric is not a named one.</exception>
    /// <exception cref="OverflowException">There are more than 65,536 rows, or a Ward distance is outside the range of a
    /// double.</exception>
    public static Dendrogram Fit<T>(in ReadOnlyTensorSpan<T> observations,
        LinkageMethod method = LinkageMethod.Single, DistanceMetric metric = DistanceMetric.Euclidean)
        where T : struct, INumberBase<T>
    {
        ValidateMethod(method);
        if (method == LinkageMethod.Ward && metric != DistanceMetric.Euclidean)
        {
            throw new NumericsArgumentException("Ward linkage requires Euclidean distances.", nameof(metric));
        }

        var distances = Distances.Pairwise(observations, metric);
        return Build(distances, method, nameof(observations));
    }

    /// <summary>Clusters a copy of a condensed distance vector. For Ward linkage supply observations to Fit.</summary>
    /// <exception cref="NumericsArgumentException">There are no distances, the length is not a number of pairs, a
    /// distance is negative or not finite, or the method is Ward linkage.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The method is not a named one.</exception>
    public static Dendrogram FromDistances(ReadOnlySpan<double> distances, LinkageMethod method = LinkageMethod.Single)
    {
        ValidateMethod(method);
        if (method == LinkageMethod.Ward)
        {
            throw new NumericsArgumentException("Ward linkage requires the original observations.", nameof(method));
        }

        return Build(distances.ToArray(), method, nameof(distances));
    }

    private static void ValidateMethod(LinkageMethod method)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)method, (uint)LinkageMethod.Ward, nameof(method));
    }

    // Updates the distances in place. Errors name the public argument that they came from.
    private static Dendrogram Build(double[] distances, LinkageMethod method, string name)
    {
        var n = Distances.RowCount(distances, name);
        if (n < 2)
        {
            throw new NumericsArgumentException("At least two observations are required.", name);
        }

        foreach (var distance in distances)
        {
            if (!double.IsFinite(distance) || distance < 0)
            {
                throw new NumericsArgumentException("Clustering requires finite nonnegative distances.", name);
            }
        }

        // The distance between slots i < j is at offsets[i] + j.
        var offsets = new int[n];
        for (var i = 0; i < n; i++)
        {
            offsets[i] = (int)((long)i * (2 * n - i - 1) / 2) - i - 1;
        }

        var sizes = new int[n];
        Array.Fill(sizes, 1);
        var chain = new int[n];
        var length = 0;
        var joins = new (ClusterMerge Merge, int Step)[n - 1];
        for (var step = 0; step < joins.Length; step++)
        {
            if (length == 0)
            {
                chain[length++] = Array.FindIndex(sizes, static size => size != 0);
            }

            // Extend until the last two clusters are mutual nearest neighbors. Keeping the prefix
            // avoids rediscovering the whole chain after each merge.
            int a, b;
            double height;
            while (true)
            {
                a = chain[length - 1];
                b = length > 1 ? chain[length - 2] : -1;
                height = b < 0 ? double.PositiveInfinity : distances[Index(offsets, a, b)];
                // Two loops avoid finding the smaller slot for each candidate. The lowest slot must still come first.
                for (var k = 0; k < a; k++)
                {
                    if (sizes[k] != 0 && distances[offsets[k] + a] < height)
                    {
                        b = k;
                        height = distances[offsets[k] + a];
                    }
                }

                var row = offsets[a];
                for (var k = a + 1; k < n; k++)
                {
                    if (sizes[k] != 0 && distances[row + k] < height)
                    {
                        b = k;
                        height = distances[row + k];
                    }
                }

                if (length > 1 && b == chain[length - 2])
                {
                    length -= 2;
                    break;
                }

                chain[length++] = b;
            }

            if (a > b)
            {
                (a, b) = (b, a);
            }

            for (var k = 0; k < n; k++)
            {
                if (sizes[k] == 0 || k == a || k == b)
                {
                    continue;
                }

                var target = Index(offsets, b, k);
                distances[target] = Update(method, distances[Index(offsets, a, k)], distances[target],
                    height, sizes[a], sizes[b], sizes[k]);
            }

            sizes[b] += sizes[a];
            sizes[a] = 0;
            joins[step] = (new ClusterMerge(a, b, height, sizes[b]), step);
        }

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

        return new Dendrogram(merges);
    }

    private static int Index(int[] offsets, int a, int b)
    {
        return a < b ? offsets[a] + b : offsets[b] + a;
    }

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
