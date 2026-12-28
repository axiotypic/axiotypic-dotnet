// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Modeling.Tables;

public sealed partial class CountTable
{
    /// <summary>Counts one observation per frame row. Repeated keys add one each.</summary>
    /// <remarks>Axis names select columns. Keys must be present, typed and declared. Unseen combinations have count zero.</remarks>
    public static CountTable FromFrame(IReadOnlyDataFrame frame, TableAxis[] axes, CellMask? support = null,
        int maxCells = DefaultMaxCells) => ReadFrame(frame, axes, null, support, maxCells);

    /// <summary>Reads one already aggregated count per key from an Int32 or Int64 column.</summary>
    /// <remarks>Omitted combinations have count zero. Duplicate keys, including repeated zero counts, are errors.</remarks>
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
        var rows = new int[columns.RowCount];
        for (var i = 0; i < layout.Axes.Count; i++)
        {
            var axis = layout.Axes[i];
            if (axis.Name == countColumn)
                throw new ArgumentException("The count column cannot also identify a level.", nameof(countColumn));
            axis.Encode(columns, layout.Strides[i], rows);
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
                case IReadOnlySeries<long> longs when !column.IsCategorical:
                    ReadCounts(longs, rows, counts, mask, nameof(frame));
                    break;
                case IReadOnlySeries<int> integers when !column.IsCategorical:
                    ReadCounts(integers, rows, counts, mask, nameof(frame));
                    break;
                default:
                    throw new ArgumentException($"'{countColumn}' requires noncategorical Int32 or Int64 counts.", nameof(frame));
            }
        }

        return new CountTable(layout, counts, mask, rows);
    }

    private static void ReadCounts<T>(IReadOnlySeries<T> column, int[] rows, long[] counts, CellMask mask, string parameter)
        where T : struct, System.Numerics.IBinaryInteger<T>
    {
        var values = FrameSeries<T>.Values(column, parameter);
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
