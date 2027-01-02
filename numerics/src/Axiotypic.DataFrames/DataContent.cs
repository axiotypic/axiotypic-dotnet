// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Content;

namespace Axiotypic.DataFrames;

/// <summary>Describes frames, series and statistics as tables, and holds the words for values that have no other text.</summary>
internal static class DataContent
{
    // These are styled text and not strings, so that a formatter for strings leaves them alone.
    public static readonly RichText Na = NaValue.NaValueLabel;
    public static readonly RichText NaN = "NaN";
    public static readonly RichText Null = SeriesValue.NullLabel;

    /// <summary>A floating-point number for a table, or its name if it is not a number. No culture changes that name.</summary>
    public static object Number<T>(T value) where T : struct, IFloatingPointIeee754<T> => T.IsNaN(value) ? NaN : value;

    /// <summary>Describes a frame. It reads only the rows that it shows.</summary>
    public static RichContent Describe(IReadOnlyDataFrame frame, int rowCount, ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (frame.Count is 0)
        {
            // A table needs a column, so there is no table to show.
            return RichContent.Create(new ParagraphBlock(
                frame.Name is { } name ? RichText.Strong(name) + ": a data frame with no columns." : "A data frame with no columns."));
        }

        var count = options.Text(
            $"{rowCount:N0} {(rowCount is 1 ? "row" : "rows")} and {frame.Count:N0} {(frame.Count is 1 ? "column" : "columns")}.");
        return RichContent.Create(new TableBlock(Table(frame.GetReadOnlySeriesEnumerable(), rowCount, options))
        {
            Title = frame.Name is { } title ? RichText.FromString(title) : null,
            Notes = [count],
            CanDropColumns = true,
        });
    }

    /// <summary>Describes a series. It reads only the values that it shows.</summary>
    public static RichContent Describe(IReadOnlySeries series, ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var count = options.Text($"{series.Length:N0} {(series.Length is 1 ? "value" : "values")}.");
        return RichContent.Create(new TableBlock(Table([series], series.Length, options)) { Notes = [count] });
    }

    private static TableBlock Table(IEnumerable<IReadOnlySeries> columns, int rowCount, ContentOptions options)
    {
        var shown = Math.Min(rowCount, options.MaxRows ?? rowCount);
        var first = (shown + 1) / 2;
        var table = TableBlock.Create(
            options,
            Enumerable.Range(0, shown).Select(row => row < first ? row : row + rowCount - shown),
            [.. columns.Select(Column)]);
        return shown == rowCount ? table : new TableBlock(table) { OmittedRows = new OmittedRows(first, rowCount - shown) };
    }

    private static ContentColumn<int> Column(IReadOnlySeries series) =>
        // A caller who kept the list of columns can replace one with a shorter one. Printing the frame must not throw then.
        new(string.IsNullOrEmpty(series.Name) ? "(unnamed)" : series.Name, row => row < series.Length ? series.GetValue(row).ToCell() : null)
        {
            // A column of numbers can also hold words such as NA, so the values cannot decide. A DateTime64 counts as numeric.
            Alignment = series.IsNumeric && series.DataType is not (SeriesDataType.DateTime64 or SeriesDataType.NaDateTime64)
                ? CellAlignment.End : CellAlignment.Start,
        };
}
