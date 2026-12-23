// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.CommandLine;

/// <summary>Writes a table as text, with two spaces between the columns and a line under the headings.</summary>
internal static class TableText
{
    private const int Gap = 2;

    // A column that is narrower than this is hard to read. The terminal then breaks the lines itself.
    private const int Narrowest = 10;

    public static void Write(Table table, TextWriter output, int? width)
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

    private static void WriteRows(Table table, TextWriter output, int? width)
    {
        string[] headings = [.. table.Columns.Select(column => column.Heading)];
        int[] natural = [.. headings.Select((heading, column) => table.Rows.Select(row => DisplayText.Width(row[column])).Append(DisplayText.Width(heading)).Max())];
        var widths = width is { } limit ? Fit(natural, limit - (Gap * (natural.Length - 1))) : natural;
        WriteRow(table, output, headings, widths);
        WriteLine(table, output, [.. widths.Select(column => new string('-', column))], widths);
        foreach (var row in table.Rows)
        {
            WriteRow(table, output, row, widths);
        }
    }

    /// <summary>Narrows the widest columns, and only those, until all of them fit.</summary>
    private static int[] Fit(int[] natural, int available)
    {
        var limit = int.MaxValue;
        var (rest, left) = (available, natural.Length);
        foreach (var column in natural.Order())
        {
            if (column > rest / left)
            {
                limit = Math.Max(rest / left, Narrowest);
                break;
            }

            rest -= column;
            left--;
        }

        return [.. natural.Select(column => Math.Min(column, limit))];
    }

    private static void WriteRow(Table table, TextWriter output, IReadOnlyList<string> values, int[] widths)
    {
        IReadOnlyList<string>[] cells = [.. values.Select((value, column) => DisplayText.Wrap(value, widths[column]))];
        for (var line = 0; line < cells.Max(cell => cell.Count); line++)
        {
            WriteLine(table, output, [.. cells.Select(cell => line < cell.Count ? cell[line] : "")], widths);
        }
    }

    private static void WriteLine(Table table, TextWriter output, string[] values, int[] widths)
    {
        // Padding is written only before a value, so that no line ends with it.
        var padding = 0;
        for (var column = 0; column < values.Length; column++)
        {
            var free = widths[column] - DisplayText.Width(values[column]);
            var isRight = table.Columns[column].Alignment is TableAlignment.Right;
            if (values[column].Length > 0)
            {
                output.Write(new string(' ', padding + (isRight ? free : 0)));
                output.Write(values[column]);
                (padding, free) = (0, isRight ? 0 : free);
            }

            padding += free + Gap;
        }

        output.WriteLine();
    }
}
