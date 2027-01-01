// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace Axiotypic.Benchmarking;

/// <summary>New divided by old for one measure, once for each pair of processes.</summary>
/// <param name="Part">The part of the program that takes the measure.</param>
/// <param name="Measure">The name of the measure.</param>
/// <param name="Values">The ratios.</param>
/// <param name="CanFail">Whether a slow result fails the comparison. If not, the table only reports it.</param>
internal sealed record Ratios(string Part, string Measure, List<double> Values, bool CanFail = true);

/// <summary>
/// Returns the ratios of a row for each column, which are empty for a part that was not asked for. Returns null when the
/// older version does not have it. Throws <see cref="InvalidDataException"/> when the versions do not compare. Any other
/// exception, such as a <see cref="WorkerEndedException"/>, stops the table, so that it does not count as finished.
/// </summary>
/// <param name="name">The name of the row.</param>
/// <param name="parts">The parts to measure.</param>
/// <param name="firstPair">The number of the first pair. A repeated measurement goes on with new numbers.</param>
internal delegate Ratios[]? Measurement(string name, string[] parts, int firstPair);

/// <summary>
/// Compares an older version of the library with the one in this checkout, edits included. The two take turns on the
/// same machine, so a slow spell falls on both.
/// </summary>
internal static class VersionTable
{
    // A finished table ends with one or two of these lines. Without any, the program stopped before the end.
    internal const string SlowerLine = "Slower both times: ";
    internal const string IncomparableLine = "Could not compare: ";
    internal const string PassedLine = "No slowdown beyond the limit in any ";

    /// <summary>
    /// Writes a table of new divided by old. A measure that is slower is measured once more with new pairs, and fails only
    /// when it is slower again. Returns 1 when something fails or cannot be compared.
    /// </summary>
    /// <param name="commits">The older commit and the one in this checkout.</param>
    /// <param name="row">What a row is, such as "model".</param>
    /// <param name="columns">The heading of each measure.</param>
    /// <param name="names">The name of each row.</param>
    /// <param name="parts">The parts to measure.</param>
    /// <param name="pairs">How many pairs of processes give each result.</param>
    /// <param name="limit">The ratio of new to old above which a result is slower.</param>
    /// <param name="measure">Takes the measures of a row.</param>
    /// <param name="output">Where the table goes.</param>
    /// <param name="record">
    /// Takes the results as rows of data, or null. The table rounds them, and leaves out the ratio of each pair.
    /// </param>
    internal static int Write((string Old, string New) commits, string row, string[] columns, IEnumerable<string> names, string[] parts,
        int pairs, double limit, Measurement measure, TextWriter output, Action<JsonObject>? record = null)
    {
        output.WriteLine($"### {commits.Old} and {commits.New}");
        output.WriteLine();
        output.WriteLine($"{Machine.Name()}, {Environment.ProcessorCount} processors, {RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture}, {RuntimeInformation.FrameworkDescription}. {pairs} pairs of processes for each result.");
        output.WriteLine();
        output.WriteLine("Each result is new divided by old: the median over the pairs, and an interval for it. Above 1, the new code is slower.");
        output.WriteLine();
        output.WriteLine($"| {char.ToUpperInvariant(row[0])}{row[1..]} | {string.Join(" | ", columns)} |");
        output.WriteLine($"| --- |{string.Concat(columns.Select(_ => " --- |"))}");
        List<string> slower = [], incomparable = [];
        foreach (var name in names)
        {
            Ratios[]? ratios, again = null;
            Judgment?[] first, second;
            try
            {
                ratios = measure(name, parts, 0);
                if (ratios is null)
                {
                    output.WriteLine($"| {name} | new |{Empty()}");
                    record?.Invoke(new() { ["kind"] = "new", ["name"] = name });
                    continue;
                }

                first = Judge(ratios);
                string[] slow = [.. ratios.Zip(first).Where(p => p.First.CanFail && p.Second?.Verdict == Verdict.Slower)
                    .Select(p => p.First.Part).Distinct()];
                second = new Judgment?[first.Length];
                if (slow is not [])
                {
                    again = measure(name, slow, pairs)!;
                    second = Judge(again);
                }
            }
            catch (InvalidDataException error)
            {
                incomparable.Add($"{name} ({error.Message})");
                output.WriteLine($"| {name} | failed |{Empty()}");
                record?.Invoke(Incomparable(name, error.Message));
                continue;
            }

            // Only now, because the second round can show that the versions do not compare. Then the first says nothing.
            Record(name, ratios, 1);
            Record(name, again ?? [], 2);

            var cells = new string[ratios.Length];
            for (var i = 0; i < cells.Length; i++)
            {
                cells[i] = Cell(first[i], second[i], ratios[i].CanFail);
                if (ratios[i].CanFail && first[i]?.Verdict == Verdict.Slower && second[i]!.Verdict == Verdict.Slower)
                {
                    slower.Add($"{name} ({ratios[i].Measure})");
                }
            }

            output.WriteLine($"| {name} | {string.Join(" | ", cells)} |");
        }

        output.WriteLine();
        output.WriteLine(ReportTables.Invariant($"A result above the limit has its whole interval above {limit:0.0##}, and an *unclear* one has the limit inside its interval. A result above the limit is measured again with new pairs. **Slower** means above the limit both times."));
        output.WriteLine();
        if (slower is not [])
        {
            output.WriteLine($"{SlowerLine}{string.Join(", ", slower)}.");
            output.WriteLine();
        }

        if (incomparable is not [])
        {
            output.WriteLine($"{IncomparableLine}{string.Join(", ", incomparable)}.");
        }

        if (slower is [] && incomparable is [])
        {
            output.WriteLine($"{PassedLine}{row}.");
            return 0;
        }

        return 1;

        string Empty() => string.Concat(columns.Skip(1).Select(_ => " |"));

        void Record(string name, Ratios[] ratios, int round)
        {
            foreach (var ratio in ratios.Where(r => r.Values.Count > 0))
            {
                record?.Invoke(new()
                {
                    ["kind"] = "ratio",
                    ["name"] = name,
                    ["part"] = ratio.Part,
                    ["measure"] = ratio.Measure,
                    ["round"] = round,
                    ["canFail"] = ratio.CanFail,
                    ["ratios"] = new JsonArray([.. ratio.Values.Select(v => JsonValue.Create(v))]),
                });
            }
        }

        Judgment?[] Judge(Ratios[] ratios) => [.. ratios.Select(r => r.Values.Count == 0 ? null : Judgment.Of(r.Values, limit))];
    }

    /// <summary>The row of data for a case that could not be compared, or for all of them when the name is null.</summary>
    internal static JsonObject Incomparable(string? name, string reason) =>
        new() { ["kind"] = "incomparable", ["name"] = name, ["reason"] = reason };

    /// <summary>
    /// Says that nothing could be compared, because the timing code of this checkout does not build with the older library.
    /// Returns 1.
    /// </summary>
    internal static int WriteIncomparable(string commit, string row, string reason, TextWriter output)
    {
        output.WriteLine($"### {commit}");
        output.WriteLine();
        output.WriteLine($"{IncomparableLine}any {row} ({reason}).");
        return 1;
    }

    private static string Cell(Judgment? first, Judgment? second, bool canFail)
    {
        if (first is null)
        {
            return "";
        }

        if (first.Verdict != Verdict.Slower || !canFail)
        {
            return Text(first) + first.Verdict switch
            {
                Verdict.Slower => " *above the limit*",
                Verdict.Unclear => " *unclear*",
                Verdict.Faster => " faster",
                _ => "",
            };
        }

        return $"{Text(first)}, then {Text(second!)} {(second!.Verdict == Verdict.Slower ? "**slower**" : "*not confirmed*")}";

        static string Text(Judgment judgment) =>
            ReportTables.Invariant($"{judgment.Median:F2} ({judgment.Low:F2} to {judgment.High:F2})");
    }
}
