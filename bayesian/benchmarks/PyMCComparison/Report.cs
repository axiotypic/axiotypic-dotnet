// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;

namespace Axiotypic.Statistics.Bayesian.PyMCComparison;

/// <summary>Writes Markdown tables from one file of results, or compares several. Each cell is a median over repeats.</summary>
internal static class Report
{
    private static readonly string[] s_parts = ["matched", "defaults"];

    /// <summary>The rows of one file. Its name, which the person who ran it chose, stands for the machine.</summary>
    private sealed record Results(string Name, JsonElement Machine, JsonElement[] Rows)
    {
        internal static Results Read(string file)
        {
            var rows = File.ReadLines(file).Select(line => JsonElement.Parse(line)).ToArray();
            return new(Path.GetFileNameWithoutExtension(file), rows[0], rows[1..]);
        }

        internal double[] Values(string part, string kind, string model, string engine, Func<JsonElement, double> value) =>
            [.. Rows.Where(r => Text(r, "part") == part && Text(r, "kind") == kind && Text(r, "model") == model
                && Text(r, "engine") == engine).Select(value).Order()];
    }

    internal static void Write(IEnumerable<string> files, TextWriter output)
    {
        var results = files.Select(Results.Read).ToArray();
        Machines(results, output);
        foreach (var part in s_parts)
        {
            Relative(part, results, output);
        }

        Warnings(results, output);

        if (results is [var only])
        {
            foreach (var part in s_parts)
            {
                Fits(part, only, output);
            }
        }
        else
        {
            output.WriteLine("In the next tables, a number in brackets is the value divided by the one for the first machine.");
            output.WriteLine();
            foreach (var part in s_parts)
            {
                Across($"Seconds to sample with {Name(part)} settings", part, "fit", r => Number(r, "sampling"), results, output);
                Across($"Microseconds per step with {Name(part)} settings", part, "fit",
                    r => 1e6 * Number(r, "sampling") / Steps(r), results, output);
            }
        }

        Across("Microseconds per gradient on one thread", "gradients", "gradient", r => 1e6 * Number(r, "seconds"), results, output);
        Across("Seconds from the start of a process to its end", "launch", "launch", r => Number(r, "seconds"), results, output);
        Agreement(results, output);
    }

    private static void Machines(Results[] results, TextWriter output)
    {
        Head("Machines", ["", .. results.Select(r => r.Name)], 1 + results.Length, output);
        var different = new List<string>();
        foreach (var field in results[0].Machine.EnumerateObject().Where(f => f.Name != "kind"))
        {
            var values = results.Select(r => r.Machine.TryGetProperty(field.Name, out var v) ? v.ToString() : "").ToArray();
            output.WriteLine($"| {field.Name} | {string.Join(" | ", values)} |");
            // The other fields describe the machine, which is what the files are meant to compare.
            if (field.Name is "dotNet" or "python" or "packages" or "blas" or "library" or "inputs" or "settings"
                or "harness" or "repeats"
                // A file without Python says nothing about its versions.
                && values.Where(v => v.Length > 0).Distinct().Count() > 1)
            {
                different.Add(field.Name);
            }
        }

        output.WriteLine();
        if (different.Count > 0)
        {
            output.WriteLine($"**The files also differ in: {string.Join(", ", different)}.** A gap between them need not come from the machine.");
            output.WriteLine();
        }
    }

    // The ratio cancels the speed of the machine, so it is the first thing to compare.
    private static void Relative(string part, Results[] results, TextWriter output)
    {
        var models = Models.Names.Where(m => results.Any(r => Rates(r, m, "axiotypic").Length > 0)).ToArray();
        if (models.Length == 0)
        {
            return;
        }

        var pairs = (from r in results
                     from engine in Study.Engines[1..]
                     where models.Any(m => Rates(r, m, engine).Length > 0)
                     select (Results: r, Engine: engine)).ToArray();
        if (pairs.Length == 0)
        {
            return;
        }

        Head($"Bulk ESS/s of Axiotypic divided by that of each engine, with {Name(part)} settings",
            ["Model", .. pairs.Select(p => $"{p.Results.Name} / {p.Engine}")], 1, output);
        foreach (var model in models)
        {
            var cells = pairs.Select(p =>
            {
                var (r, e) = p;
                double[] ours = Rates(r, model, "axiotypic"), theirs = Rates(r, model, e);
                return ours.Length == 0 || theirs.Length == 0 ? ""
                    : Invariant($"{(ours[0] <= theirs[^1] && theirs[0] <= ours[^1] ? "~" : "")}{Middle(ours) / Middle(theirs):G2}")
                        + (Quality.Of(r, part, model, "axiotypic").Doubtful || Quality.Of(r, part, model, e).Doubtful ? " !" : "");
            });
            output.WriteLine($"| {model} | {string.Join(" | ", cells)} |");
        }

        output.WriteLine();
        output.WriteLine("Above 1, Axiotypic is faster. A `~` marks a pair whose repeats overlap, so the order is not clear.");
        output.WriteLine("A `!` marks a pair where a fit of either engine has a warning in the table of sampler warnings.");
        output.WriteLine();

        double[] Rates(Results r, string model, string engine) =>
            r.Values(part, "fit", model, engine, row => Number(row, "bulk") / Number(row, "sampling"));
    }

    // Fits that ran into trouble can be fast and wrong, so the warnings stay next to the ratios in every report.
    private static void Warnings(Results[] results, TextWriter output)
    {
        var rows = (from r in results
                    from part in s_parts
                    from model in Models.Names
                    from engine in Study.Engines
                    let quality = Quality.Of(r, part, model, engine)
                    where quality.Doubtful
                    select (r.Name, part, model, engine, quality)).ToArray();
        if (rows.Length == 0)
        {
            return;
        }

        Head("Sampler warnings", ["Machine", "Settings", "Model", "Engine", "Divergences", "Draws at the depth limit",
            "Largest R-hat", "Smallest bulk ESS"], 4, output);
        foreach (var (name, part, model, engine, q) in rows)
        {
            output.WriteLine(Invariant($"| {name} | {part} | {model} | {engine} | {q.Divergences:N0} | {q.DepthHits:N0} | {q.RHat:F3} | {q.Bulk:N0} |"));
        }

        output.WriteLine();
        output.WriteLine("Counts are sums over all repeats, and the last two columns give the worst repeat. A row is here for a divergence,");
        output.WriteLine("a draw at the depth limit, an R-hat above 1.01 or a bulk ESS below 400.");
        output.WriteLine();
    }

    /// <summary>The warnings of every repeat of one engine on one model.</summary>
    private sealed record Quality(double Divergences, double DepthHits, double RHat, double Bulk)
    {
        internal bool Doubtful => Divergences > 0 || DepthHits > 0 || RHat > 1.01 || Bulk < 400;

        internal static Quality Of(Results results, string part, string model, string engine)
        {
            double[] Values(string name) => results.Values(part, "fit", model, engine, r => Number(r, name));
            return new(Values("divergences").Sum(), Values("depthHits").Sum(), Values("rHat").LastOrDefault(1),
                Values("bulk").FirstOrDefault(double.PositiveInfinity));
        }
    }

    private static void Fits(string part, Results results, TextWriter output)
    {
        var fits = results.Rows.Where(r => Text(r, "kind") == "fit" && Text(r, "part") == part).ToArray();
        if (fits.Length == 0)
        {
            return;
        }

        Head($"Fits with {Name(part)} settings", ["Model", "Engine", "Seconds to sample", "Seconds to convert", "Bulk ESS/s", "Range",
            "Tail ESS/s", "Steps (1,000)", "Bulk ESS per 1,000 steps"], 2, output);
        foreach (var cell in fits.GroupBy(r => (Model: Text(r, "model"), Engine: Text(r, "engine")))
            .OrderBy(g => Array.IndexOf(Models.Names, g.Key.Model)).ThenBy(g => Array.IndexOf(Study.Engines, g.Key.Engine)))
        {
            double Median(Func<JsonElement, double> value) => Middle([.. cell.Select(value).Order()]);
            var rates = cell.Select(r => Number(r, "bulk") / Number(r, "sampling")).Order().ToArray();
            output.WriteLine(Invariant($"| {cell.Key.Model} | {cell.Key.Engine} | {Digits(Median(r => Number(r, "sampling")))} | {Digits(Median(r => Number(r, "conversion")))} | {Digits(Middle(rates))} | {Digits(rates[0])} to {Digits(rates[^1])} | {Digits(Median(r => Number(r, "tail") / Number(r, "sampling")))} | {Median(Steps) / 1000:N0} | {Median(r => 1000 * Number(r, "bulk") / Steps(r)):F1} |"));
        }

        output.WriteLine();
    }

    private static void Across(string title, string part, string kind, Func<JsonElement, double> value, Results[] results,
        TextWriter output)
    {
        var rows = (from model in Models.Names
                    from engine in Study.Engines
                    let cells = results.Select(r => r.Values(part, kind, model, engine, value)).ToArray()
                    where cells.Any(c => c.Length > 0)
                    select (model, engine, cells)).ToArray();
        if (rows.Length == 0)
        {
            return;
        }

        Head(title, ["Model", "Engine", .. results.Select(r => r.Name)], 2, output);
        foreach (var (model, engine, cells) in rows)
        {
            var text = cells.Select((c, i) => c.Length == 0 ? "" : i == 0 || cells[0].Length == 0 ? Digits(Middle(c))
                : Invariant($"{Digits(Middle(c))} ({Middle(c) / Middle(cells[0]):F2})"));
            output.WriteLine($"| {model} | {engine} | {string.Join(" | ", text)} |");
        }

        output.WriteLine();
    }

    private static void Agreement(Results[] results, TextWriter output)
    {
        var rows = results.SelectMany(r => r.Rows.Where(row => Text(row, "kind") == "agreement").Select(row => (r.Name, Row: row)))
            .ToArray();
        if (rows.Length == 0)
        {
            return;
        }

        Head("Agreement with the Axiotypic posterior", ["Machine", "Settings", "Model", "Engine", "Comparisons",
            "Largest difference in standard errors", "Largest gap in posterior SDs"], 4, output);
        foreach (var (name, r) in rows)
        {
            var largest = Math.Max(Number(r, "means"), Number(r, "squares"));
            output.WriteLine(Invariant($"| {name} | {Text(r, "part")} | {Text(r, "model")} | {Text(r, "engine")} | {Number(r, "comparisons"):N0} | {largest:F2} | {Number(r, "largestGapInDeviations"):F3} |"));
        }

        output.WriteLine();
    }

    private static string Name(string part) => part == "defaults" ? "default" : part;

    private static void Head(string title, string[] columns, int left, TextWriter output)
    {
        output.WriteLine($"### {title}");
        output.WriteLine();
        output.WriteLine($"| {string.Join(" | ", columns)} |");
        output.WriteLine($"| {string.Join(" | ", columns.Select((_, i) => i < left ? "---" : "---:"))} |");
    }

    private static double Middle(double[] sorted) => (sorted[sorted.Length / 2] + sorted[(sorted.Length - 1) / 2]) / 2;

    private static double Steps(JsonElement row) => Number(row, "steps") + Number(row, "warmupSteps");

    // Three significant digits, without an exponent.
    private static string Digits(double value)
    {
        var decimals = value == 0 ? 0 : Math.Clamp(2 - (int)Math.Floor(Math.Log10(Math.Abs(value))), 0, 6);
        return value.ToString($"N{decimals}", CultureInfo.InvariantCulture);
    }

    private static string Text(JsonElement row, string name) =>
        row.TryGetProperty(name, out var value) ? value.GetString()! : "";

    private static double Number(JsonElement row, string name) => row.GetProperty(name).GetDouble();

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
