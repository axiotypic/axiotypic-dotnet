// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>
/// An immutable tree of clusters. Each leaf represents one observation and each branch joins two clusters. Node
/// numbers follow the SciPy linkage convention.
/// </summary>
public sealed class Dendrogram
{
    private readonly ClusterMerge[] _merges;
    private readonly int[] _leaves;

    internal Dendrogram(ClusterMerge[] merges)
    {
        _merges = merges;
        _leaves = new int[ObservationCount];
        Walk(0, _leaves, orderLeaves: true);
    }

    /// <summary>The number of observations in the original input.</summary>
    public int ObservationCount => _merges.Length + 1;

    /// <summary>Merge i creates node n + i, where nodes 0 through n - 1 are the original observations.</summary>
    public ReadOnlySpan<ClusterMerge> Merges => _merges;

    /// <summary>Original observation indices in left-to-right leaf order.</summary>
    public ReadOnlySpan<int> Leaves => _leaves;

    /// <summary>Returns labels in original observation order, joining all merges at or below the threshold.</summary>
    /// <remarks>Labels start at zero and increase from left to right in the tree.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The threshold is NaN.</exception>
    public int[] CutByDistance(double threshold)
    {
        if (double.IsNaN(threshold))
        {
            throw new ArgumentOutOfRangeException(nameof(threshold));
        }

        var included = 0;
        while (included < _merges.Length && _merges[included].Distance <= threshold)
        {
            included++;
        }

        return Cut(included);
    }

    /// <summary>
    /// Returns labels for at most the requested number of clusters. Includes all merges tied at the cut height.
    /// Requesting at least n clusters leaves every observation separate.
    /// </summary>
    /// <remarks>
    /// The result has one label per input observation in the original row order. Labels start at zero and increase
    /// from left to right in the tree. Observations with the same label belong to the same cluster.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The number of clusters is not positive.</exception>
    public int[] CutByCount(int maxClusters)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxClusters);
        var included = Math.Max(0, ObservationCount - maxClusters);
        while (included > 0 && included < _merges.Length
            && _merges[included].Distance == _merges[included - 1].Distance)
        {
            included++;
        }

        return Cut(included);
    }

    private int[] Cut(int included)
    {
        var labels = new int[ObservationCount];
        Walk(included, labels, orderLeaves: false);
        return labels;
    }

    // An explicit stack also handles a single-linkage tree whose depth is n - 1.
    // Each subtree occupies a contiguous interval of the leaf order.
    private void Walk(int included, int[] output, bool orderLeaves)
    {
        var stack = new int[ObservationCount];
        var top = 0;
        var position = 0;
        var label = 0;
        stack[top++] = ObservationCount + _merges.Length - 1;
        while (top > 0)
        {
            var node = stack[--top];
            var index = node - ObservationCount;
            if (index >= included)
            {
                stack[top++] = _merges[index].Right;
                stack[top++] = _merges[index].Left;
            }
            else if (orderLeaves)
            {
                output[position++] = node;
            }
            else
            {
                var end = position + (index < 0 ? 1 : _merges[index].Count);
                while (position < end)
                {
                    output[_leaves[position++]] = label;
                }

                label++;
            }
        }
    }
}
