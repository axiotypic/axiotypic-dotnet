// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.Benchmarking;

/// <summary>New divided by old for one measure, once for each pair of processes.</summary>
internal sealed record Ratios(string Measure, List<double> Values);

/// <summary>
/// Compares an older version of the library with the one in this checkout, edits included. The two take turns on the
/// same machine, so a slow spell falls on both.
/// </summary>
internal static class VersionTable
{
    /// <summary>
    /// Writes a table of new divided by old. Returns 1 when something is slower or cannot be compared.
    /// </summary>
    /// <param name="commits">The older commit and the one in this checkout.</param>
    /// <param name="row">What a row is, such as "model".</param>
    /// <param name="columns">The heading of each measure.</param>
    /// <param name="names">The name of each row.</param>
    /// <param name="pairs">How many pairs of processes give each cell.</param>
    /// <param name="limit">The ratio of new to old above which a cell is slower.</param>
    /// <param name="measure">
    /// Returns the ratios of a row for each column, which are empty for a measure that was not asked for. Returns null when
    /// the older version does not have it. Throws <see cref="InvalidDataException"/> when the versions do not compare.
    /// </param>
    /// <param name="output">Where the table goes.</param>
    internal static int Write((string Old, string New) commits, string row, string[] columns, IEnumerable<string> names, int pairs,
        double limit, Func<string, Ratios[]?> measure, TextWriter output)
    {
        output.WriteLine($"### {commits.Old} and {commits.New}");
        output.WriteLine();
        output.WriteLine($"{Machine.Name()}, {Environment.ProcessorCount} processors, {RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture}, {RuntimeInformation.FrameworkDescription}. {pairs} pairs of processes for each {row}.");
        output.WriteLine();
        output.WriteLine("Each cell is new divided by old: the median over the pairs, and an interval for it. Above 1, the new code is slower.");
        output.WriteLine();
        output.WriteLine($"| {char.ToUpperInvariant(row[0])}{row[1..]} | {string.Join(" | ", columns)} |");
        output.WriteLine($"| --- |{string.Concat(columns.Select(_ => " --- |"))}");
        var failures = new List<string>();
        foreach (var name in names)
        {
            Ratios[]? ratios;
            try
            {
                ratios = measure(name);
            }
            catch (InvalidDataException error)
            {
                failures.Add($"{name} ({error.Message})");
                output.WriteLine($"| {name} | failed |{Empty()}");
                continue;
            }

            if (ratios is null)
            {
                output.WriteLine($"| {name} | new |{Empty()}");
                continue;
            }

            var cells = ratios.Select(r => r.Values.Count == 0 ? null : Judgment.Of(r.Values, limit)).ToArray();
            output.WriteLine($"| {name} | {string.Join(" | ", cells.Select(Cell))} |");
            failures.AddRange(ratios.Zip(cells).Where(p => p.Second?.Verdict == Verdict.Slower)
                .Select(p => $"{name} ({p.First.Measure})"));
        }

        output.WriteLine();
        output.WriteLine(ReportTables.Invariant($"**Slower** means that the whole interval is above the limit of {limit:0.0##}, and *unclear* that the interval contains it."));
        output.WriteLine();
        output.WriteLine(failures is [] ? $"No {row} is slower beyond the limit." : $"Failed: {string.Join(", ", failures)}.");
        return failures is [] ? 0 : 1;

        string Empty() => string.Concat(columns.Skip(1).Select(_ => " |"));
    }

    private static string Cell(Judgment? judgment) => judgment is null ? ""
        : ReportTables.Invariant($"{judgment.Median:F2} ({judgment.Low:F2} to {judgment.High:F2})") + judgment.Verdict switch
        {
            Verdict.Slower => " **slower**",
            Verdict.Unclear => " *unclear*",
            Verdict.Faster => " faster",
            _ => "",
        };
}
