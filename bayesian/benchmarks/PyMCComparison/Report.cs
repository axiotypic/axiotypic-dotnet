// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Benchmarking;
using static Axiotypic.Benchmarking.ReportTables;

namespace Axiotypic.Statistics.Bayesian.PyMCComparison;

/// <summary>Writes Markdown tables from one file of results, or compares several. Each cell is a median over repeats.</summary>
internal static class Report
{
    private static readonly string[] s_parts = ["matched", "defaults"];

    private static double[] Values(Results results, string part, string kind, string model, string engine,
        Func<JsonElement, double> value) =>
        [.. results.Rows.Where(r => TextOf(r, "part") == part && TextOf(r, "kind") == kind && TextOf(r, "model") == model
            && TextOf(r, "engine") == engine).Select(value).Order()];

    internal static void Write(IEnumerable<string> files, TextWriter output)
    {
        var results = files.Select(Results.Read).ToArray();
        Machines(results, output);
        foreach (var result in results)
        {
            // Machines takes the columns from the first file, which may predate the Stan comparison.
            if (!results[0].Machine.TryGetProperty("cmdStan", out _) && result.Machine.TryGetProperty("cmdStan", out var version))
            {
                output.WriteLine($"{result.Name} used CmdStan {version} with `{TextOf(result.Machine, "compiler")}`.");
                output.WriteLine();
            }

            foreach (var row in result.Rows.Where(row => TextOf(row, "kind") == "driver"))
            {
                output.WriteLine($"{result.Name} took {Digits(NumberOf(row, "seconds"))} seconds to compile the shared CmdStan entry point.");
                output.WriteLine();
            }
        }

        Across("Seconds to compile each Stan model in C++", "stan", "compile", r => NumberOf(r, "seconds"), results, output);
        StanAgreement(results, output);
        foreach (var part in s_parts)
        {
            Relative(part, results, output);
        }

        Warnings(results, output);
        if (results.Any(r => r.Machine.TryGetProperty("cmdStan", out _)))
        {
            Diagnostics(results, output);
        }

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
                Across($"Seconds to sample with {Name(part)} settings", part, "fit", r => NumberOf(r, "sampling"), results, output);
                Across($"Microseconds per step with {Name(part)} settings", part, "fit",
                    r => 1e6 * NumberOf(r, "sampling") / Steps(r), results, output);
            }
        }

        Across("Microseconds per gradient on one thread", "gradients", "gradient", r => 1e6 * NumberOf(r, "seconds"), results, output);
        Across("Seconds from the start of a process to its end", "launch", "launch", r => NumberOf(r, "seconds"), results, output);
        Agreement(results, output);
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
                if (e == "stan" && r.Rows.Any(row => TextOf(row, "part") == part && TextOf(row, "model") == model
                    && TextOf(row, "engine") == e && TextOf(row, "kind") == "agreement" && !row.GetProperty("agree").GetBoolean()))
                {
                    return "**disagree**";
                }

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
            Values(r, part, "fit", model, engine, row => NumberOf(row, "bulk") / NumberOf(row, "sampling"));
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
            double[] All(string name) => Values(results, part, "fit", model, engine, r => NumberOf(r, name));
            return new(All("divergences").Sum(), All("depthHits").Sum(), All("rHat").LastOrDefault(1),
                All("bulk").FirstOrDefault(double.PositiveInfinity));
        }
    }

    private static void Fits(string part, Results results, TextWriter output)
    {
        var fits = results.Rows.Where(r => TextOf(r, "kind") == "fit" && TextOf(r, "part") == part).ToArray();
        if (fits.Length == 0)
        {
            return;
        }

        Head($"Fits with {Name(part)} settings", ["Model", "Engine", "Seconds to sample", "Seconds to convert", "Bulk ESS/s", "Range",
            "Tail ESS/s", "Steps (1,000)", "Bulk ESS per 1,000 steps"], 2, output);
        foreach (var cell in fits.GroupBy(r => (Model: TextOf(r, "model"), Engine: TextOf(r, "engine")))
            .OrderBy(g => Array.IndexOf(Models.Names, g.Key.Model)).ThenBy(g => Array.IndexOf(Study.Engines, g.Key.Engine)))
        {
            double Median(Func<JsonElement, double> value) => Middle([.. cell.Select(value).Order()]);
            var rates = cell.Select(r => NumberOf(r, "bulk") / NumberOf(r, "sampling")).Order().ToArray();
            output.WriteLine(Invariant($"| {cell.Key.Model} | {cell.Key.Engine} | {Digits(Median(r => NumberOf(r, "sampling")))} | {Digits(Median(r => NumberOf(r, "conversion")))} | {Digits(Middle(rates))} | {Digits(rates[0])} to {Digits(rates[^1])} | {Digits(Median(r => NumberOf(r, "tail") / NumberOf(r, "sampling")))} | {Median(Steps) / 1000:N0} | {Median(r => 1000 * NumberOf(r, "bulk") / Steps(r)):F1} |"));
        }

        output.WriteLine();
    }

    private static void Across(string title, string part, string kind, Func<JsonElement, double> value, Results[] results,
        TextWriter output)
    {
        var rows = (from model in Models.Names
                    from engine in Study.Engines
                    let cells = results.Select(r => Values(r, part, kind, model, engine, value)).ToArray()
                    where cells.Any(c => c.Length > 0)
                    select (model, engine, cells)).ToArray();
        if (rows.Length == 0)
        {
            return;
        }

        Head(title, ["Model", "Engine", .. results.Select(r => r.Name)], 2, output);
        foreach (var (model, engine, cells) in rows)
        {
            output.WriteLine($"| {model} | {engine} | {string.Join(" | ", Medians(cells))} |");
        }

        output.WriteLine();
    }

    private static void Diagnostics(Results[] results, TextWriter output)
    {
        if (!results.Any(r => r.Rows.Any(row => TextOf(row, "kind") == "fit")))
        {
            return;
        }

        Head("Sampling diagnostics", ["Machine", "Settings", "Model", "Engine", "Bulk ESS/s", "Microseconds per step",
            "Divergences", "Largest R-hat"], 4, output);
        foreach (var result in results)
        {
            var fits = result.Rows.Where(r => TextOf(r, "kind") == "fit");
            foreach (var group in fits.GroupBy(r => (Part: TextOf(r, "part"), Model: TextOf(r, "model"), Engine: TextOf(r, "engine"))))
            {
                var (part, model, engine) = group.Key;
                var rate = Middle([.. group.Select(r => NumberOf(r, "bulk") / NumberOf(r, "sampling")).Order()]);
                var step = Middle([.. group.Select(r => 1e6 * NumberOf(r, "sampling") / Steps(r)).Order()]);
                var quality = Quality.Of(result, part, model, engine);
                output.WriteLine(Invariant($"| {result.Name} | {part} | {model} | {engine} | {Digits(rate)} | {Digits(step)} | {quality.Divergences:N0} | {quality.RHat:F4} |"));
            }
        }

        output.WriteLine();
        output.WriteLine("Rates and times are medians. Steps include warmup. Divergences are totals over retained draws across all repeats.");
        output.WriteLine();
    }

    private static void StanAgreement(Results[] results, TextWriter output)
    {
        var rows = results.SelectMany(r => r.Rows.Where(row => TextOf(row, "kind") == "agreement"
            && TextOf(row, "engine") == "stan").Select(row => (r.Name, Row: row))).ToArray();
        if (rows.Length == 0)
        {
            return;
        }

        Head("Stan posterior agreement with Axiotypic", ["Machine", "Settings", "Model", "Mean coordinate", "SD coordinate",
            "Comparisons", "Mean gap", "SD gap", "Limit", "Result"], 5, output);
        foreach (var (name, row) in rows)
        {
            var verdict = row.GetProperty("agree").GetBoolean() ? "pass" : "**disagree**";
            output.WriteLine(Invariant($"| {name} | {TextOf(row, "part")} | {TextOf(row, "model")} | {TextOf(row, "worstMean")} | {TextOf(row, "worstDeviation")} | {NumberOf(row, "comparisons"):N0} | {NumberOf(row, "means"):F2} | {NumberOf(row, "deviations"):F2} | {NumberOf(row, "limit")} | {verdict} |"));
        }

        output.WriteLine();
        output.WriteLine("Gaps are the largest differences in combined Monte Carlo standard errors. Disagreeing fits have no speed ratio.");
        output.WriteLine();
    }

    private static void Agreement(Results[] results, TextWriter output)
    {
        var rows = results.SelectMany(r => r.Rows.Where(row => TextOf(row, "kind") == "agreement"
            && TextOf(row, "engine") != "stan").Select(row => (r.Name, Row: row)))
            .ToArray();
        if (rows.Length == 0)
        {
            return;
        }

        Head("Agreement with the Axiotypic posterior", ["Machine", "Settings", "Model", "Engine", "Comparisons",
            "Largest difference in standard errors", "Largest gap in posterior SDs"], 4, output);
        foreach (var (name, r) in rows)
        {
            var largest = Math.Max(NumberOf(r, "means"), NumberOf(r, "squares"));
            output.WriteLine(Invariant($"| {name} | {TextOf(r, "part")} | {TextOf(r, "model")} | {TextOf(r, "engine")} | {NumberOf(r, "comparisons"):N0} | {largest:F2} | {NumberOf(r, "largestGapInDeviations"):F3} |"));
        }

        output.WriteLine();
    }

    private static string Name(string part) => part == "defaults" ? "default" : part;

    private static double Steps(JsonElement row) => NumberOf(row, "steps") + NumberOf(row, "warmupSteps");
}
