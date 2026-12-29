// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling.Tables;

public sealed partial class CountTable
{
    /// <summary>Counts one observation per frame row. Repeated keys add one each.</summary>
    /// <remarks>
    /// Axis names select columns. Keys must be present, typed and declared. Unseen combinations have count zero.
    /// The source row map needs one Int32 per observation, independently of the cell limit.
    /// </remarks>
    public static CountTable FromFrame(IReadOnlyDataFrame frame, TableAxis[] axes, CellMask? support = null,
        int maxCells = DefaultMaxCells) => ReadFrame(frame, axes, null, support, maxCells);

    /// <summary>Reads one already aggregated count per key from an Int32 or Int64 column.</summary>
    /// <remarks>
    /// <para>
    /// Each row supplies a total for a distinct combination of axis keys. Use <see cref="FromFrame"/>
    /// instead when each row represents one observation. The count column must be noncategorical
    /// and contain only present, nonnegative values.
    /// </para>
    /// Omitted combinations have count zero. Duplicate keys, including repeated zero counts, are errors.
    /// </remarks>
    public static CountTable FromCells(IReadOnlyDataFrame frame, TableAxis[] axes, string countColumn,
        CellMask? support = null, int maxCells = DefaultMaxCells)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(countColumn);
        return ReadFrame(frame, axes, countColumn, support, maxCells);
    }

    private static CountTable ReadFrame(IReadOnlyDataFrame frame, TableAxis[] axes, string? countColumn,
        CellMask? support, int maxCells)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(axes);
        var layout = new TableLayout(axes, maxCells);
        var mask = CheckSupport(layout, support);
        var columns = new FrameColumnIndex(frame);
        if (columns.RowCount > Array.MaxLength)
            throw new ArgumentException(
                $"The row map needs {columns.RowCount} entries. The limit is {Array.MaxLength}.", nameof(frame));
        if (countColumn is not null && columns.RowCount > layout.Size)
            throw new ArgumentException(
                $"The frame has {columns.RowCount} rows for only {layout.Size} distinct cells.", nameof(frame));

        int[] rows = [];
        for (var i = 0; i < layout.Axes.Count; i++)
        {
            var axis = layout.Axes[i];
            if (axis.Name == countColumn)
                throw new ArgumentException("The count column cannot also identify a level.", nameof(countColumn));
            rows = axis.Encode(columns, layout.Strides[i], rows);
        }

        var counts = new long[layout.Size];
        if (countColumn is null)
        {
            for (var row = 0; row < rows.Length; row++)
            {
                var cell = rows[row];
                if (!mask[cell])
                    throw new ArgumentException($"Observation at row {row} belongs to excluded cell {cell}.", nameof(frame));
                counts[cell] = checked(counts[cell] + 1);
            }
        }
        else
        {
            if (!columns.TryFind(countColumn, out var match))
                throw FrameExtensions.Missing(countColumn, nameof(frame));
            if (match.Second is not null)
                throw FrameExtensions.Ambiguous(countColumn, nameof(frame));

            var column = columns[match.First].Series;
            switch (column)
            {
                case IReadOnlySeries<long> longs
                    when column.ItemType == typeof(long) && column.DataType == SeriesDataType.Int64:
                    ReadCounts(longs, rows, counts, mask, nameof(frame));
                    break;
                case IReadOnlySeries<int> integers
                    when column.ItemType == typeof(int) && column.DataType == SeriesDataType.Int32:
                    ReadCounts(integers, rows, counts, mask, nameof(frame));
                    break;
                default:
                    throw new ArgumentException(
                        $"'{MessageText.Describe(countColumn)}' requires noncategorical Int32 or Int64 counts.",
                        nameof(frame));
            }
        }

        return new CountTable(layout, counts, mask, rows);
    }

    private static void ReadCounts<T>(IReadOnlySeries<T> column, int[] rows, long[] counts, CellMask mask, string parameter)
        where T : struct, System.Numerics.IBinaryInteger<T>
    {
        if (FrameSeries<T>.Categories(column, parameter) is { IsEmpty: false })
            throw new ArgumentException($"Count column '{MessageText.Describe(column.Name)}' must be noncategorical.",
                parameter);
        var values = FrameSeries<T>.Values(column, parameter);
        if (values.Length != rows.Length)
            throw new ArgumentException(
                $"Column '{MessageText.Describe(column.Name)}' supplies {values.Length} rows. Expected {rows.Length}.",
                parameter);

        var seen = new bool[counts.Length];
        for (var row = 0; row < rows.Length; row++)
        {
            var cell = rows[row];
            if (seen[cell])
                throw new ArgumentException($"Duplicate count for cell {cell} at row {row}.", parameter);
            if (CategorySet.IsMissing(values[row]) || T.IsNegative(values[row]))
                throw new ArgumentException($"Missing or negative count at row {row}.", parameter);
            if (!mask[cell] && !T.IsZero(values[row]))
                throw new ArgumentException($"Nonzero count at row {row} belongs to excluded cell {cell}.", parameter);
            seen[cell] = true;
            counts[cell] = long.CreateChecked(values[row]);
        }
    }
}
