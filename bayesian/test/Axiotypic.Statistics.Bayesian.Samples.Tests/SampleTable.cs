// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Statistics.Bayesian.Samples;

/// <summary>Reads a sample's plain text table by row label or position, and by column heading.</summary>
internal sealed class SampleTable
{
    private readonly List<(string Label, Dictionary<string, string> Cells)> _rows = [];

    public SampleTable(string[] lines, string firstColumn)
    {
        var header = Assert.Single(Enumerable.Range(0, lines.Length - 1), i =>
            lines[i].TrimStart().StartsWith(firstColumn + "  ", StringComparison.Ordinal) && lines[i + 1].StartsWith('-', StringComparison.Ordinal));

        // The rule under the headings gives the width of each column, including spaces inside a name.
        var rule = lines[header + 1];
        var widths = rule.Split("  ").Select(part => part.Length).ToArray();
        var columns = Cells(lines[header]).ToArray();
        foreach (var line in lines.Skip(header + 2).TakeWhile(line => line.Length > 0))
        {
            var cells = Cells(line).ToArray();
            _rows.Add((cells[0], columns.Zip(cells).ToDictionary(StringComparer.Ordinal)));
        }

        IEnumerable<string> Cells(string line)
        {
            var padded = line.PadRight(rule.Length);
            var start = 0;
            foreach (var width in widths)
            {
                yield return padded.Substring(start, width).Trim();
                start += width + 2;
            }
        }
    }

    /// <summary>Returns the lines under one heading, up to the next heading at the same level.</summary>
    public static string[] Section(string[] lines, string heading, char underline = '=')
    {
        var start = Assert.Single(Enumerable.Range(0, lines.Length - 1), i =>
            lines[i] == heading && lines[i + 1] == new string(underline, heading.Length));
        var end = Array.FindIndex(lines, start + 2, line => line.Length > 0 && line.All(c => c == underline));
        return lines[(start + 2)..(end < 0 ? lines.Length : end - 1)];
    }

    /// <summary>Reads a single value from a sentence such as "Mean precise fraction: 0.5109".</summary>
    public static double Value(string[] lines, string prefix)
    {
        var line = Assert.Single(lines, text => text.StartsWith(prefix, StringComparison.Ordinal));
        return double.Parse(line.AsSpan(prefix.Length), CultureInfo.InvariantCulture);
    }

    /// <summary>The first cell of each row. A label can repeat, but only a unique one finds a row.</summary>
    public IEnumerable<string> Labels => _rows.Select(row => row.Label);

    /// <summary>The cells of each row by column heading, in the order that the sample printed them.</summary>
    public IReadOnlyList<IReadOnlyDictionary<string, string>> Rows => [.. _rows.Select(row => row.Cells)];

    public string this[string row, string column] => Assert.Single(_rows, item => item.Label == row).Cells[column];

    public double Number(string row, string column) => double.Parse(this[row, column], CultureInfo.InvariantCulture);
}
