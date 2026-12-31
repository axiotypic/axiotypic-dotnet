// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Samples;

/// <summary>Reads what the samples print.</summary>
internal static class SampleOutput
{
    /// <summary>The rows that the C# and F# versions of a sample print, after a check that their text is the same.</summary>
    /// <param name="name">The name of the sample, without an extension.</param>
    /// <param name="limit">How long each version may run. Without a value, it is the limit for most samples.</param>
    public static async Task<string[]> BothLanguagesAsync(string name, TimeSpan? limit = null)
    {
        var lines = await SampleProgram.OutputAsync(name + ".cs", limit);
        Assert.Equal(lines, await SampleProgram.OutputAsync(name + ".fsx", limit));
        return Rows(lines);
    }

    /// <summary>
    /// The sentences, headings and table rows, with a bar between the cells of a table. It leaves out empty lines and the rule
    /// under the headings of a table, so that a test does not depend on the widths of the columns.
    /// </summary>
    public static string[] Rows(string[] lines)
    {
        List<string> rows = [];
        int[] widths = [];
        for (var i = 0; i < lines.Length; i++)
        {
            if (IsRule(lines[i]))
            {
                continue;
            }

            // The rule gives the width of each column, so a cell can be empty or have spaces.
            widths = i + 1 < lines.Length && IsRule(lines[i + 1]) ? [.. lines[i + 1].Split("  ").Select(part => part.Length)]
                : lines[i].Length == 0 ? [] : widths;
            if (lines[i].Length > 0)
            {
                rows.Add(widths.Length == 0 ? lines[i] : string.Join(" | ", Cells(lines[i], widths)));
            }
        }

        return [.. rows];
    }

    private static bool IsRule(string line) => line.StartsWith('-', StringComparison.Ordinal) && line.All(c => c is '-' or ' ');

    private static IEnumerable<string> Cells(string line, int[] widths)
    {
        var start = 0;
        foreach (var width in widths)
        {
            yield return line.PadRight(start + width).Substring(start, width).Trim();
            start += width + 2;
        }
    }
}
