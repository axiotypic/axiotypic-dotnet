// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Collections.Generic;

namespace Axiotypic.DataFrames;

public static partial class DataFrameExtensions
{
    /// <summary>Records the positions of the true entries in a mask with one entry per input row.</summary>
    public static RowSelection SelectRows(this IReadOnlyDataFrame frame, bool[] mask)
    {
        ArgumentNullException.ThrowIfNull(mask);
        return frame.SelectRows(mask.AsSpan());
    }

    /// <summary>Records the positions of the true entries in input order.</summary>
    public static RowSelection SelectRows(this IReadOnlyDataFrame frame, ReadOnlySpan<bool> mask) =>
        SelectMask(IndexColumns(frame), mask);

    /// <summary>Tests each row once. The returned selection can also select aligned data outside the frame.</summary>
    public static RowSelection SelectRows(this IReadOnlyDataFrame frame, RowPredicate predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return predicate.Select(IndexColumns(frame));
    }

    /// <summary>Copies the selected rows, including repeats, with independent categories and labels.</summary>
    public static ReadOnlyDataFrame TakeRows(this IReadOnlyDataFrame frame, RowSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        var index = IndexColumns(frame);
        selection.RequireLength(index.RowCount, nameof(selection));
        return CopyRows(frame, index, selection.Positions);
    }

    /// <summary>Copies rows by zero-based position in the requested order. Positions may repeat.</summary>
    public static ReadOnlyDataFrame TakeRows(this IReadOnlyDataFrame frame, int[] indices)
    {
        ArgumentNullException.ThrowIfNull(indices);
        return frame.TakeRows(indices.AsSpan());
    }

    /// <summary>Checks all positions before copying rows in the requested order. Positions may repeat.</summary>
    public static ReadOnlyDataFrame TakeRows(this IReadOnlyDataFrame frame, ReadOnlySpan<int> indices)
    {
        var index = IndexColumns(frame);
        RowSelection.Validate(index.RowCount, indices);
        return CopyRows(frame, index, indices);
    }

    /// <summary>Copies rows whose mask entry is true, in input order. Supply one entry per row.</summary>
    public static ReadOnlyDataFrame FilterRows(this IReadOnlyDataFrame frame, bool[] mask)
    {
        ArgumentNullException.ThrowIfNull(mask);
        return frame.FilterRows(mask.AsSpan());
    }

    /// <summary>Copies rows whose mask entry is true, in input order. Supply one entry per row.</summary>
    public static ReadOnlyDataFrame FilterRows(this IReadOnlyDataFrame frame, ReadOnlySpan<bool> mask)
    {
        var index = IndexColumns(frame);
        return CopyRows(frame, index, SelectMask(index, mask).Positions);
    }

    /// <summary>Tests each row once and copies the matching rows in input order.</summary>
    public static ReadOnlyDataFrame FilterRows(this IReadOnlyDataFrame frame, RowPredicate predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        var index = IndexColumns(frame);
        return CopyRows(frame, index, predicate.Select(index).Positions);
    }

    /// <summary>Returns a contiguous range. Built-in series share values and category membership with the source.</summary>
    /// <remarks>Custom series are copied. Use <see cref="TakeRows(IReadOnlyDataFrame, int[])"/> to always copy.</remarks>
    public static ReadOnlyDataFrame SliceRows(this IReadOnlyDataFrame frame, int start, int length)
    {
        var index = IndexColumns(frame);
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(start, index.RowCount);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, index.RowCount - start);
        var result = new List<ReadOnlySeries>(index.Count);
        for (var i = 0; i < index.Count; i++)
        {
            var (name, series) = index[i];
            result.Add(Series.OperationsFor(series).View(series, name, start, length));
        }

        return new(ReadOnlyListCollection.CreateUnsafe(result), frame.Name);
    }

    /// <summary>Copies all values, categories and value labels. The result is independent of later input changes.</summary>
    public static ReadOnlyDataFrame Snapshot(this IReadOnlyDataFrame frame) =>
        CopyRows(frame, IndexColumns(frame), [], snapshot: true);

    private static RowSelection SelectMask(FrameColumnIndex index, ReadOnlySpan<bool> mask)
    {
        if (mask.Length != index.RowCount)
        {
            throw new ArgumentException($"Expected {index.RowCount} mask entries but received {mask.Length}.", nameof(mask));
        }

        return RowSelection.FromMask(mask);
    }

    private static ReadOnlyDataFrame CopyRows(IReadOnlyDataFrame frame, FrameColumnIndex index, ReadOnlySpan<int> positions, bool snapshot = false)
    {
        var result = new List<ReadOnlySeries>(index.Count);
        for (var i = 0; i < index.Count; i++)
        {
            var series = index[i].Series;
            result.Add(Series.OperationsFor(series).Copy(series, positions, snapshot));
        }

        return new(ReadOnlyListCollection.CreateUnsafe(result), frame.Name);
    }
}
