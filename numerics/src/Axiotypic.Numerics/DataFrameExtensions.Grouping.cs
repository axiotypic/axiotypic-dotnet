// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.Numerics;

public static partial class DataFrameExtensions
{
    /// <summary>Counts missing, present and distinct present values in each column, in frame order.</summary>
    /// <remarks>Scans each column once and stores one key per distinct present value in that column.</remarks>
    public static IReadOnlyList<ColumnProfile> Profile(this IReadOnlyDataFrame frame)
    {
        var index = IndexColumns(frame);
        var columns = new ColumnProfile[index.Count];
        for (int i = 0; i < columns.Length; i++)
        {
            var series = index[i].Series;
            columns[i] = Series.OperationsFor(series).Profile(series, i);
        }

        // Array.AsReadOnly would expose the array through ICollection.SyncRoot.
        return ImmutableCollectionsMarshal.AsImmutableArray(columns);
    }

    /// <summary>Copies rows with present values in every named column. Requires at least one column.</summary>
    public static ReadOnlyDataFrame DropMissing(this IReadOnlyDataFrame frame, params ColumnRef[] columns)
    {
        var index = IndexColumns(frame);
        var selected = RequireKeys(index, columns, nameof(columns));
        var keep = new bool[index.RowCount];
        Array.Fill(keep, true);
        foreach (int position in selected)
        {
            var series = index[position].Series;
            Series.OperationsFor(series).ExcludeMissing(series, keep);
        }

        return CopyRows(frame, index, RowSelection.FromMask(keep).Positions);
    }

    /// <summary>Copies rows in stable lexicographic order using the requested keys and missing positions.</summary>
    public static ReadOnlyDataFrame SortRows(this IReadOnlyDataFrame frame, params RowSort[] order)
    {
        ArgumentNullException.ThrowIfNull(order);
        var index = IndexColumns(frame);
        var columns = new ColumnRef[order.Length];
        for (int i = 0; i < order.Length; i++)
        {
            ArgumentNullException.ThrowIfNull(order[i], nameof(order));
            columns[i] = order[i].Column;
        }

        var selected = RequireKeys(index, columns, nameof(order));
        var ranks = new int[selected.Length][];
        for (int i = 0; i < selected.Length; i++)
        {
            var series = index[selected[i]].Series;
            ranks[i] = Series.OperationsFor(series).KeyCodes(series, sort: true);
        }

        var positions = Enumerable.Range(0, index.RowCount).ToArray();
        Array.Sort(positions, (a, b) =>
        {
            for (int i = 0; i < order.Length; i++)
            {
                int comparison = order[i].Compare(ranks[i][a], ranks[i][b]);
                if (comparison != 0)
                {
                    return comparison;
                }
            }

            // Array.Sort need not be stable. Break a complete tie with the original position.
            return a.CompareTo(b);
        });

        return CopyRows(frame, index, positions);
    }

    /// <summary>Groups rows by one or more keys in first occurrence order. Missing keys compare equal.</summary>
    /// <remarks>Membership is computed once. Keep the original series stable while using the groups,
    /// or group a snapshot to isolate the result from subsequent edits.</remarks>
    public static FrameGroups GroupByColumns(this IReadOnlyDataFrame frame, params ColumnRef[] keys)
    {
        var index = IndexColumns(frame);
        return new(index, RequireKeys(index, keys, nameof(keys)), frame.Name);
    }

    /// <summary>Copies one row per key in order of the keys' first appearances, even when keeping the last row.</summary>
    public static ReadOnlyDataFrame DistinctRows(this IReadOnlyDataFrame frame, DuplicateRetention keep, params ColumnRef[] keys)
    {
        if (!Enum.IsDefined(keep))
        {
            throw new ArgumentOutOfRangeException(nameof(keep));
        }

        ArgumentNullException.ThrowIfNull(frame);
        var groups = frame.GroupByColumns(keys);
        return CopyRows(frame, groups.Source, groups.Representatives(keep));
    }

    private static int[] RequireKeys(FrameColumnIndex index, ColumnRef[] keys, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(keys, parameterName);
        if (keys.Length == 0)
        {
            throw new ArgumentException("Specify at least one column.", parameterName);
        }

        var positions = new int[keys.Length];
        var seen = new HashSet<int>();
        for (int i = 0; i < keys.Length; i++)
        {
            var key = keys[i];
            ArgumentNullException.ThrowIfNull(key, parameterName);
            positions[i] = index.Require(key, "frame");
            if (!seen.Add(positions[i]))
            {
                throw new ArgumentException(
                    $"Column '{MessageText.Describe(key.Name)}' was requested twice.", parameterName);
            }
        }

        return positions;
    }
}
