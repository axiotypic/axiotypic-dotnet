// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>Writes a table as text, with two spaces between the columns and a line under the headings.</summary>
internal static class TableText
{
    private const int Gap = 2;

    // A column that is narrower than this is hard to read. The terminal then breaks the lines itself.
    private const int Narrowest = 10;

    // What stands in place of the columns that are left out. ASCII shows in every encoding.
    private const string Gone = "...";

    public static void Write(TextTable table, TextWriter output, int? width)
    {
        if (table.Title is { } title)
        {
            title.WriteLines(output, width);
            output.WriteLine();
        }

        if (table.Rows.Length is 0 && table.Omitted is null && table.EmptyMessage is { } message)
        {
            message.WriteLines(output, width);
        }
        else
        {
            var widths = ColumnWidths(table);
            if (table.DroppedColumns is { } describe)
            {
                (table, widths) = DropColumns(table, widths, width ?? int.MaxValue, describe);
            }

            WriteRows(table, output, widths, width);
        }

        if (table.Notes.Length > 0)
        {
            output.WriteLine();
        }

        foreach (var note in table.Notes)
        {
            note.WriteLines(output, width);
        }
    }

    private static int[] ColumnWidths(TextTable table)
    {
        int[] widths = [.. table.Headings.Select(heading => heading.Width)];
        foreach (var row in table.Rows)
        {
            for (var column = 0; column < widths.Length; column++)
            {
                widths[column] = Math.Max(widths[column], row[column].Width);
            }
        }

        return widths;
    }

    /// <summary>
    /// Leaves out columns from the middle if there are too many, or if the table is too wide even when its wide columns wrap. It
    /// always keeps the first.
    /// </summary>
    private static (TextTable Table, int[] Widths) DropColumns(
        TextTable table, int[] widths, int available, Func<int, int, bool, StyledText> describe)
    {
        if (widths.Length is 1 || (widths.Length <= table.MostColumns && widths.Sum(Least) - Gap <= available))
        {
            return (table, widths);
        }

        // Keep as many as fit beside the mark, and take them from the two ends in turn.
        var (first, last) = (1, 0);
        var most = Math.Min(widths.Length - 1, table.MostColumns);
        for (var used = Least(widths[0]) + Gone.Length; first + last < most;)
        {
            var isLast = first > last;
            used += Least(widths[isLast ? widths.Length - 1 - last : first]);
            if (used > available)
            {
                break;
            }

            (first, last) = isLast ? (first, last + 1) : (first + 1, last);
        }

        return (
            table with
            {
                Headings = Keep<StyledText>(table.Headings, Gone),
                AlignsEnd = Keep(table.AlignsEnd, false),
                Rows = [.. table.Rows.Select(row => Keep<StyledText>(row, Gone))],
                Notes = [.. table.Notes, describe(widths.Length - first - last, widths.Length, first + last < table.MostColumns)],
            },
            Keep(widths, Gone.Length));

        // The space that a column needs when it wraps, with the gap beside it.
        static int Least(int width) => Math.Min(width, Narrowest) + Gap;

        T[] Keep<T>(T[] values, T mark) => [.. values[..first], mark, .. values[^last..]];
    }

    private static void WriteRows(TextTable table, TextWriter output, int[] widths, int? width)
    {
        var limit = width is { } available ? ColumnLimit(widths, available - (Gap * (widths.Length - 1))) : int.MaxValue;
        for (var column = 0; column < widths.Length; column++)
        {
            widths[column] = Math.Min(widths[column], limit);
        }

        WriteRow(table, output, table.Headings, widths, limit);
        WriteLine(table, output, [.. widths.Select(column => (StyledText)new string('-', column))], widths);
        for (var row = 0; row <= table.Rows.Length; row++)
        {
            if (table.Omitted is { } omitted && omitted.Index == row)
            {
                omitted.Text.WriteLines(output, width);
            }

            if (row < table.Rows.Length)
            {
                WriteRow(table, output, table.Rows[row], widths, limit);
            }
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

    private static void WriteRow(TextTable table, TextWriter output, StyledText[] values, int[] widths, int limit)
    {
        // One long value need not make every row allocate a list of lines for each cell.
        if (limit != int.MaxValue)
        {
            for (var column = 0; column < widths.Length; column++)
            {
                if (widths[column] == limit && values[column].Width > limit)
                {
                    WriteWrappedRow(table, output, values, widths);
                    return;
                }
            }
        }

        WriteLine(table, output, values, widths);
    }

    private static void WriteWrappedRow(TextTable table, TextWriter output, StyledText[] values, int[] widths)
    {
        IReadOnlyList<StyledText>[] cells = [.. values.Select((value, column) => value.Wrap(widths[column]))];
        var count = cells.Max(cell => cell.Count);
        var parts = new StyledText[cells.Length];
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

    private static void WriteLine(TextTable table, TextWriter output, StyledText[] values, int[] widths)
    {
        // Padding is written only before a value, so that no line ends with it.
        var padding = 0;
        for (var column = 0; column < values.Length; column++)
        {
            var free = widths[column] - values[column].Width;
            var isRight = table.AlignsEnd[column];
            if (values[column].Text.Length > 0)
            {
                WriteSpaces(output, padding + (isRight ? free : 0));
                output.Write(values[column].ToTerminal());
                (padding, free) = (0, isRight ? 0 : free);
            }

            padding += free + Gap;
        }

        output.WriteLine();
    }

    private static void WriteSpaces(TextWriter output, int count)
    {
        const string Spaces = "                                ";
        for (; count > 0; count -= Spaces.Length)
        {
            output.Write(Spaces.AsSpan(0, Math.Min(count, Spaces.Length)));
        }
    }
}
