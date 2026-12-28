// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Statistics.Bayesian.Samples;

/// <summary>Reads a sample's plain text table by row label and column heading.</summary>
internal sealed class SampleTable
{
    private readonly Dictionary<string, Dictionary<string, string>> _rows = new(StringComparer.Ordinal);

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
            _rows.Add(cells[0], columns.Zip(cells).ToDictionary(StringComparer.Ordinal));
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

    public IEnumerable<string> Labels => _rows.Keys;

    public string this[string row, string column] => _rows[row][column];

    public double Number(string row, string column) => double.Parse(this[row, column], CultureInfo.InvariantCulture);
}
