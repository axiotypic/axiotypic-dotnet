// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>One sort key, created by Ascending or Descending on a column reference.</summary>
public sealed class RowSort
{
    internal RowSort(ColumnRef column, MissingPlacement missing, bool descending)
    {
        ArgumentNullException.ThrowIfNull(column);
        if (!Enum.IsDefined(missing))
        {
            throw new ArgumentOutOfRangeException(nameof(missing));
        }

        Column = column;
        _descending = descending;
        _missingFirst = missing == MissingPlacement.First;
    }

    private readonly bool _descending;
    private readonly bool _missingFirst;

    internal ColumnRef Column { get; }

    // A stable counting sort. The ranks of FrameKeys leave gaps only for unused categories, and -1 marks a missing key.
    internal void Sort(ReadOnlySpan<int> positions, ReadOnlySpan<int> ranks, Span<int> sorted)
    {
        int count = 0;
        foreach (int rank in ranks)
        {
            count = Math.Max(count, rank + 1);
        }

        // Missing keys take the first slot or the last. Each rank takes one between them.
        int missing = _missingFirst ? 0 : count;
        int lowest = _missingFirst ? 1 : 0;
        int highest = lowest + count - 1;

        // Count the rows in each slot one place up, so that the running total is where each slot starts.
        var starts = new int[count + 2];
        foreach (int rank in ranks)
        {
            starts[Slot(rank) + 1]++;
        }

        for (int i = 1; i < starts.Length; i++)
        {
            starts[i] += starts[i - 1];
        }

        foreach (int position in positions)
        {
            sorted[starts[Slot(ranks[position])]++] = position;
        }

        int Slot(int rank) => rank < 0 ? missing : _descending ? highest - rank : lowest + rank;
    }
}
