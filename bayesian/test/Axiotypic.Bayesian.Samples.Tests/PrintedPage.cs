// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Bayesian.Samples;

/// <summary>The text of a sample. It finds a value by the first cell of its row and the heading of its column.</summary>
internal sealed class PrintedPage
{
    private readonly List<(string[] Headings, string[][] Rows)> _tables = [];

    private PrintedPage(string[] lines)
    {
        Lines = lines;
        for (var i = 1; i < lines.Length; i++)
        {
            // The dashes under the headings show where each column starts and ends.
            if (lines[i].StartsWith('-') && lines[i].All(mark => mark is '-' or ' '))
            {
                var columns = Columns(lines[i]);
                _tables.Add((Cells(lines[i - 1], columns),
                    [.. lines.Skip(i + 1).TakeWhile(line => line.Length > 0).Select(line => Cells(line, columns))]));
            }
        }
    }

    public string[] Lines { get; }

    public static async Task<PrintedPage> ReadAsync(string sample, TimeSpan? limit = null) =>
        new(await SampleProgram.OutputAsync(sample, limit));

    /// <summary>The one cell of the page with this row and column.</summary>
    public string Text(string row, string column)
    {
        var found = from table in _tables
                    let index = Array.IndexOf(table.Headings, column)
                    where index >= 0
                    from cells in table.Rows
                    where cells[0] == row
                    select cells[index];
        return Assert.Single(found);
    }

    public double Number(string row, string column) => double.Parse(Text(row, column), CultureInfo.InvariantCulture);

    /// <summary>The most that rounding can have changed a number that has no exponent: half a unit in its last place.</summary>
    public double Rounding(string row, string column)
    {
        var text = Text(row, column);
        var point = text.IndexOf('.', StringComparison.Ordinal);
        return 0.5 * Math.Pow(10, point < 0 ? 0 : point + 1 - text.Length);
    }

    private static Range[] Columns(string dashes)
    {
        var columns = new List<Range>();
        for (var start = 0; start < dashes.Length;)
        {
            var length = dashes.AsSpan(start).IndexOf(' ');
            var end = length < 0 ? dashes.Length : start + length;
            columns.Add(start..end);
            for (start = end; start < dashes.Length && dashes[start] == ' '; start++)
            {
            }
        }

        return [.. columns];
    }

    // A line can end before its last columns, because the writer leaves out the spaces at its end.
    private static string[] Cells(string line, Range[] columns) =>
        Array.ConvertAll(columns, column => column.Start.Value >= line.Length ? "" : line[column.Start.Value..Math.Min(column.End.Value, line.Length)].Trim());
}
