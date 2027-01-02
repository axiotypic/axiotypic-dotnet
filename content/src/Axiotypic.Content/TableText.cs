// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>Writes a table as text, with two spaces between the columns and a line under the headings.</summary>
internal static class TableText
{
    private const int Gap = 2;

    // A column that is narrower than this is hard to read. The terminal then breaks the lines itself.
    private const int Narrowest = 10;

    // Keep typical numbers together without letting an arbitrarily long integer set the minimum width.
    private const int LongestNumber = 32;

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
            var (widths, least) = ColumnWidths(table);
            if (table.DroppedColumns is { } describe)
            {
                (table, widths, least) = DropColumns(table, widths, least, width ?? int.MaxValue, describe);
            }

            WriteRows(table, output, widths, least, width);
        }

        var notes = Notes(table, table.Headings.Length, 0);
        if (notes.Length > 0)
        {
            output.WriteLine();
        }

        foreach (var note in notes)
        {
            note.WriteLines(output, width);
        }
    }

    /// <summary>The notes for a table that keeps so many columns from each end, with the one about rounding if it applies.</summary>
    private static StyledText[] Notes(TextTable table, int first, int last) =>
        table.RoundedNote?.Invoke(first, last) is { } rounded ? [.. table.Notes, rounded] : table.Notes;

    /// <summary>The width that each column wants, and the least that it can have.</summary>
    private static (int[] Widths, int[] Least) ColumnWidths(TextTable table)
    {
        int[] widths = [.. table.Headings.Select(heading => heading.Width)];
        int[] least = [.. widths.Select(width => Math.Min(width, Narrowest))];
        foreach (var row in table.Rows)
        {
            for (var column = 0; column < widths.Length; column++)
            {
                var cell = row[column].Width;
                widths[column] = Math.Max(widths[column], cell);

                // Part of a number on a line reads as another number, such as 7.01E-0 for 7.01E-06.
                var keepsWhole = cell is > Narrowest and <= LongestNumber && table.AlignsEnd[column] && IsNumber(row[column].Text);
                least[column] = Math.Max(least[column], keepsWhole ? cell : Math.Min(cell, Narrowest));
            }
        }

        return (widths, least);
    }

    /// <summary>Whether a text has digits and nothing that a number in digits cannot have.</summary>
    private static bool IsNumber(string text) =>
        text.Any(char.IsAsciiDigit) && text.All(character => character is 'E' || !(char.IsLetter(character) || char.IsWhiteSpace(character)));

    /// <summary>
    /// Leaves out columns from the middle if there are too many, or if the table is too wide even when its wide columns wrap. It
    /// always keeps the first.
    /// </summary>
    private static (TextTable Table, int[] Widths, int[] Least) DropColumns(
        TextTable table, int[] widths, int[] least, int available, Func<int, int, bool, StyledText> describe)
    {
        var total = widths.Length + table.MissingColumns;
        if (total is 1 || (total <= table.MostColumns && least.Sum(width => (long)width + Gap) - Gap <= available))
        {
            return (table, widths, least);
        }

        // Keep as many as fit beside the mark, and take them from the two ends in turn.
        var (first, last) = (1, 0);
        var most = Math.Min(total - 1, table.MostColumns);
        for (long used = least[0] + Gap + TableLimit.Mark.Length; first + last < most;)
        {
            var isLast = first > last;
            used += least[isLast ? widths.Length - 1 - last : first] + Gap;
            if (used > available)
            {
                break;
            }

            (first, last) = isLast ? (first, last + 1) : (first + 1, last);
        }

        return (
            table with
            {
                Headings = Keep<StyledText>(table.Headings, TableLimit.Mark),
                AlignsEnd = Keep(table.AlignsEnd, false),
                Rows = [.. table.Rows.Select(row => Keep<StyledText>(row, TableLimit.Mark))],
                Notes = [.. Notes(table, first, last), describe(total - first - last, total, first + last < table.MostColumns)],
                RoundedNote = null,
            },
            Keep(widths, TableLimit.Mark.Length),
            Keep(least, TableLimit.Mark.Length));

        T[] Keep<T>(T[] values, T mark) => [.. values[..first], mark, .. values[^last..]];
    }

    private static void WriteRows(TextTable table, TextWriter output, int[] widths, int[] least, int? width)
    {
        var limit = width is { } available ? ColumnLimit(widths, least, available - (Gap * (widths.Length - 1))) : int.MaxValue;
        for (var column = 0; column < widths.Length; column++)
        {
            widths[column] = Math.Min(widths[column], Math.Max(limit, least[column]));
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

    /// <summary>
    /// Leave narrow columns alone and divide the remaining space among the wider ones. A column that needs more than its share
    /// gets what it needs.
    /// </summary>
    /// <returns>The width to limit each column to. It is at least that of a column that is easy to read, even if that does not fit.</returns>
    public static int ColumnLimit(int[] widths, int[] least, int available)
    {
        if (widths.Sum(width => (long)width) <= available)
        {
            return int.MaxValue;
        }

        // The total never decreases as the limit grows. Find the largest limit that fits.
        var lower = Narrowest;
        var upper = available;
        while (lower < upper)
        {
            var limit = lower + ((upper - lower + 1) / 2);
            long total = 0;
            for (var column = 0; column < widths.Length; column++)
            {
                total += Math.Min(widths[column], Math.Max(limit, least[column]));
            }

            if (total <= available)
            {
                lower = limit;
            }
            else
            {
                upper = limit - 1;
            }
        }

        return lower;
    }

    private static void WriteRow(TextTable table, TextWriter output, StyledText[] values, int[] widths, int limit)
    {
        // One long value need not make every row allocate a list of lines for each cell.
        if (limit != int.MaxValue)
        {
            for (var column = 0; column < widths.Length; column++)
            {
                if (values[column].Width > widths[column])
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
