// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using static Axiotypic.Benchmarking.ReportTables;

namespace Axiotypic.Benchmarking.Suite;

/// <summary>Writes Markdown tables from the results of a suite. Each cell is a median over repeats.</summary>
internal static class SuiteReport
{
    private sealed record Key(string Part, string Case, int Size, string Unit);

    internal static void Write(string other, IEnumerable<string> files, TextWriter output)
    {
        var results = files.Select(Results.Read).ToArray();
        Key[] keys =
        [
            .. results.SelectMany(r => r.Rows).Select(KeyOf).Distinct().OrderBy(k => Array.IndexOf(SuiteProgram.Parts, k.Part))
                .ThenBy(k => k.Case, StringComparer.Ordinal).ThenBy(k => k.Size),
        ];
        Machines(results, output);
        Relative(other, results, keys, output);
        if (results.Length > 1)
        {
            output.WriteLine("In the next tables, a number in brackets is the value divided by the one for the first machine.");
            output.WriteLine();
        }

        foreach (var part in keys.GroupBy(k => k.Part))
        {
            Head($"Microseconds for one call, {Name(part.Key)}", ["Case", "Size", "Library", .. results.Select(r => r.Name)], 3, output);
            foreach (var key in part)
            {
                foreach (var engine in (string[])["axiotypic", other.ToLowerInvariant()])
                {
                    var cells = results.Select(r => Seconds(r, key, engine).Select(s => 1e6 * s).ToArray()).ToArray();
                    if (cells.Any(c => c.Length > 0))
                    {
                        output.WriteLine($"{Label(key)} {(engine == "axiotypic" ? "Axiotypic" : other)} | {string.Join(" | ", Medians(cells))} |");
                    }
                }
            }

            output.WriteLine();
        }

        Agreement(results, keys, output);
    }

    // The ratio cancels the speed of the machine, so it is the first thing to compare.
    private static void Relative(string other, Results[] results, Key[] keys, TextWriter output)
    {
        var engine = other.ToLowerInvariant();
        results = [.. results.Where(r => keys.Any(k => Seconds(r, k, engine).Length > 0))];
        if (results.Length == 0)
        {
            return;
        }

        foreach (var part in keys.GroupBy(k => k.Part))
        {
            Head($"Time of {other} divided by that of Axiotypic, {Name(part.Key)}", ["Case", "Size", .. results.Select(r => r.Name)], 2, output);
            foreach (var key in part)
            {
                var cells = results.Select(r =>
                {
                    double[] ours = Seconds(r, key, "axiotypic"), theirs = Seconds(r, key, engine);
                    return ours.Length == 0 || theirs.Length == 0 ? ""
                        : (ours[0] <= theirs[^1] && theirs[0] <= ours[^1] ? "~" : "") + Digits(Middle(theirs) / Middle(ours));
                });
                output.WriteLine($"{Label(key)} {string.Join(" | ", cells)} |");
            }

            output.WriteLine();
        }

        output.WriteLine($"Above 1, Axiotypic is faster, and below 1, {other} is. A `~` marks a pair whose repeats overlap, so the order is not clear.");
        output.WriteLine();
    }

    private static void Agreement(Results[] results, Key[] keys, TextWriter output)
    {
        var rows = (from r in results
                    from key in keys
                    from row in r.Rows
                    where TextOf(row, "kind") == "check" && KeyOf(row) == key
                    select (r.Name, key, row)).ToArray();
        if (rows.Length == 0)
        {
            return;
        }

        Head("Gap between the two answers", ["Machine", "Threads", "Case", "Size", "Gap", "Tolerance"], 4, output);
        foreach (var (name, key, row) in rows)
        {
            output.WriteLine(Invariant($"| {name} | {key.Part} {Label(key)} {NumberOf(row, "gap"):G2} | {NumberOf(row, "tolerance"):G2} |"));
        }

        output.WriteLine();
    }

    private static double[] Seconds(Results results, Key key, string engine) =>
        [.. results.Rows.Where(r => TextOf(r, "kind") == "time" && TextOf(r, "engine") == engine && KeyOf(r) == key)
            .Select(r => NumberOf(r, "seconds")).Order()];

    private static Key KeyOf(JsonElement row) =>
        new(TextOf(row, "part"), TextOf(row, "case"), row.GetProperty("size").GetInt32(), TextOf(row, "unit"));

    private static string Label(Key key) => Invariant($"| {key.Case} | {key.Size:N0} {key.Unit} |");

    private static string Name(string part) => part == "one-thread" ? "on one thread" : "with the default number of threads";
}
