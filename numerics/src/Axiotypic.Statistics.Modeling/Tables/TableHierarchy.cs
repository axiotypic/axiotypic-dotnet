// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling.Tables;

// Keys are ordered table positions. No display label, packed axis bit or model schema participates in identity.
internal sealed class TableHierarchy(CountTable table, int maxTerms, int maxColumns)
{
    private readonly SortedDictionary<int[], int> _widths = new(Comparer<int[]>.Create(Compare));
    private readonly Dictionary<string, int> _positions = table.Axes.Select((axis, index) => (axis.Name, index))
        .ToDictionary(pair => pair.Name, pair => pair.index, StringComparer.Ordinal);
    private int _columns;

    internal int[] Add(IReadOnlyList<TableAxis> axes, string parameter)
    {
        // A single k-way interaction needs 2^k terms and the product of the level counts in columns.
        // Stop before enumerating any subsets, even if every axis has only one level.
        long subsets = 1;
        long columns = 1;
        var positions = new int[axes.Count];
        for (var i = 0; i < axes.Count; i++)
        {
            var axis = axes[i];
            if (!_positions.TryGetValue(axis.Name, out var index) || !axis.SameKeys(table.Axes[index]))
                throw new ArgumentException(
                    $"Unknown axis or inconsistent ordered levels for '{MessageText.Describe(axis.Name)}'.", parameter);
            positions[i] = index;
            subsets *= 2;
            columns *= axis.LevelCount;
            CheckLimits(subsets, columns, maxTerms, maxColumns);
        }

        Array.Sort(positions);
        Visit(positions, new int[positions.Length], 0, 0, 1);
        return positions;
    }

    // Only descend after checking the single-generator bound. Depth is at most 30 for Int32 limits.
    private void Visit(int[] axes, int[] path, int next, int length, int width)
    {
        var key = path[..length];
        if (!_widths.ContainsKey(key))
        {
            CheckLimits(_widths.Count + 1L, (long)_columns + width, maxTerms, maxColumns);
            _widths.Add(key, width);
            _columns += width;
        }

        for (var i = next; i < axes.Length; i++)
        {
            path[length] = axes[i];
            var levels = table.Axes[axes[i]].LevelCount;
            Visit(axes, path, i + 1, length + 1, checked(width * (levels - 1)));
        }
    }

    internal ImmutableArray<TableTerm> Bind(int[] fixedAxes)
    {
        var fixedSet = fixedAxes.ToHashSet();
        return _widths.Select(pair => new TableTerm(table, pair.Key, pair.Value, fixedSet)).ToImmutableArray();
    }

    private static void CheckLimits(long terms, long columns, int maxTerms, int maxColumns)
    {
        if (terms > maxTerms)
            throw new ArgumentOutOfRangeException(nameof(maxTerms), maxTerms,
                $"The hierarchy needs at least {terms} terms. The limit is {maxTerms}.");
        if (columns > maxColumns)
            throw new ArgumentOutOfRangeException(nameof(maxColumns), maxColumns,
                $"The hierarchy needs at least {columns} candidate columns. The limit is {maxColumns}.");
    }

    private static int Compare(int[] left, int[] right)
    {
        var order = left.Length.CompareTo(right.Length);
        return order != 0 ? order : left.AsSpan().SequenceCompareTo(right);
    }
}
