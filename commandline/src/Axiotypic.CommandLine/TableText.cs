// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.CommandLine;

/// <summary>Writes a table as text, with two spaces between the columns and a line under the headings.</summary>
internal static class TableText
{
    private const int Gap = 2;

    // A column that is narrower than this is hard to read. The terminal then breaks the lines itself.
    private const int Narrowest = 10;

    public static void Write(Table table, StringWriter output, int? width)
    {
        if (table.Title is { } title)
        {
            output.WriteLine(title);
            output.WriteLine();
        }

        if (table.Rows.Count is 0 && table.EmptyMessage is { } message)
        {
            output.WriteLine(message);
        }
        else
        {
            WriteRows(table, output, width);
        }

        if (table.Notes.Count > 0)
        {
            output.WriteLine();
        }

        foreach (var note in table.Notes)
        {
            output.WriteLine(note);
        }
    }

    private static void WriteRows(Table table, StringWriter output, int? width)
    {
        string[] headings = [.. table.Columns.Select(column => column.Heading)];
        int[] widths = [.. headings.Select(DisplayText.Width)];
        foreach (var row in table.Rows)
        {
            for (var column = 0; column < widths.Length; column++)
            {
                widths[column] = Math.Max(widths[column], DisplayText.Width(row[column]));
            }
        }

        var limit = width is { } available ? ColumnLimit(widths, available - (Gap * (widths.Length - 1))) : int.MaxValue;
        for (var column = 0; column < widths.Length; column++)
        {
            widths[column] = Math.Min(widths[column], limit);
        }

        WriteRow(table, output, headings, widths, limit);
        WriteLine(table, output, [.. widths.Select(column => new string('-', column))], widths);
        foreach (var row in table.Rows)
        {
            WriteRow(table, output, row, widths, limit);
        }
    }

    /// <summary>Leave narrow columns alone and divide the remaining space among the wider ones.</summary>
    private static int ColumnLimit(int[] widths, int available)
    {
        var left = widths.Length;
        foreach (var column in widths.Order())
        {
            if (column > available / left)
            {
                return Math.Max(available / left, Narrowest);
            }

            available -= column;
            left--;
        }

        return int.MaxValue;
    }

    private static void WriteRow(Table table, StringWriter output, IReadOnlyList<string> values, int[] widths, int limit)
    {
        // One long value need not make every row allocate a list of lines for each cell.
        if (limit != int.MaxValue)
        {
            for (var column = 0; column < widths.Length; column++)
            {
                if (widths[column] == limit && DisplayText.Width(values[column]) > limit)
                {
                    WriteWrappedRow(table, output, values, widths);
                    return;
                }
            }
        }

        WriteLine(table, output, values, widths);
    }

    private static void WriteWrappedRow(Table table, StringWriter output, IReadOnlyList<string> values, int[] widths)
    {
        IReadOnlyList<string>[] cells = [.. values.Select((value, column) => DisplayText.Wrap(value, widths[column]))];
        var count = cells.Max(cell => cell.Count);
        var parts = new string[cells.Length];
        for (var line = 0; line < count; line++)
        {
            for (var column = 0; column < parts.Length; column++)
            {
                var cell = cells[column];
                parts[column] = line < cell.Count ? cell[line] : "";
            }

            WriteLine(table, output, parts, widths);
        }
    }

    private static void WriteLine(Table table, StringWriter output, IReadOnlyList<string> values, int[] widths)
    {
        // Padding is written only before a value, so that no line ends with it.
        var padding = 0;
        for (var column = 0; column < values.Count; column++)
        {
            var free = widths[column] - DisplayText.Width(values[column]);
            var isRight = table.Columns[column].Alignment is TableAlignment.Right;
            if (values[column].Length > 0)
            {
                _ = output.GetStringBuilder().Append(' ', padding + (isRight ? free : 0)).Append(values[column]);
                (padding, free) = (0, isRight ? 0 : free);
            }

            padding += free + Gap;
        }

        output.WriteLine();
    }
}
