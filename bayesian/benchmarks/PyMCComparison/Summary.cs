// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;

namespace Axiotypic.Statistics.Bayesian.PyMCComparison;

/// <summary>Turns recorded rows into the Markdown tables of the report. Each cell is a median over repeats.</summary>
internal static class Summary
{
    internal static void Write(string file, TextWriter output)
    {
        var rows = File.ReadLines(file).Select(line => JsonElement.Parse(line)).ToArray();
        foreach (var protocol in new[] { "matched", "defaults" })
        {
            var fits = rows.Where(r => Text(r, "kind") == "fit" && Text(r, "protocol") == protocol).ToArray();
            if (fits.Length > 0)
            {
                Fits(protocol, fits, output);
            }
        }

        Seconds("gradient", "Microseconds per gradient on one thread", 1e6, rows, output);
        Seconds("launch", "Seconds from the start of a process to its end", 1, rows, output);
        var agreement = rows.Where(r => Text(r, "kind") == "agreement").ToArray();
        if (agreement.Length > 0)
        {
            output.WriteLine("### Agreement with the Axiotypic posterior");
            output.WriteLine();
            output.WriteLine("| Settings | Model | Engine | Comparisons | Largest difference in standard errors | Largest gap in posterior SDs |");
            output.WriteLine("| --- | --- | --- | ---: | ---: | ---: |");
            foreach (var r in agreement)
            {
                var largest = Math.Max(Number(r, "means"), Number(r, "squares"));
                output.WriteLine(Invariant($"| {Text(r, "protocol")} | {Text(r, "model")} | {Text(r, "engine")} | {Number(r, "comparisons"):N0} | {largest:F2} | {Number(r, "largestGapInDeviations"):F3} |"));
            }

            output.WriteLine();
        }
    }

    private static void Fits(string protocol, JsonElement[] fits, TextWriter output)
    {
        output.WriteLine($"### Fits with {protocol} settings");
        output.WriteLine();
        output.WriteLine("| Model | Engine | Seconds | Bulk ESS/s | Tail ESS/s | Range of bulk ESS/s | Steps (1,000) | Bulk ESS per 1,000 steps | Divergences | Largest R-hat |");
        output.WriteLine("| --- | --- | ---: | ---: | ---: | --- | ---: | ---: | ---: | ---: |");
        foreach (var cell in fits.GroupBy(r => (Model: Text(r, "model"), Engine: Text(r, "engine")))
            .OrderBy(g => Array.IndexOf(Models.Names, g.Key.Model)).ThenBy(g => Array.IndexOf(Study.Engines, g.Key.Engine)))
        {
            double Median(Func<JsonElement, double> value) => Middle(cell.Select(value));
            static double Steps(JsonElement r) => (Number(r, "steps") + Number(r, "warmupSteps")) / 1000;
            var rates = cell.Select(r => Number(r, "bulk") / Number(r, "sampling")).Order().ToArray();
            output.WriteLine(Invariant($"| {cell.Key.Model} | {cell.Key.Engine} | {Median(r => Number(r, "sampling")):G3} | {Middle(rates):N0} | {Median(r => Number(r, "tail") / Number(r, "sampling")):N0} | {rates[0]:N0} to {rates[^1]:N0} | {Median(Steps):N0} | {Median(r => Number(r, "bulk") / Steps(r)):F1} | {cell.Sum(r => Number(r, "divergences")):N0} | {cell.Max(r => Number(r, "rHat")):F3} |"));
        }

        output.WriteLine();
    }

    private static void Seconds(string kind, string title, double scale, JsonElement[] all, TextWriter output)
    {
        var rows = all.Where(r => Text(r, "kind") == kind).ToLookup(r => (Text(r, "model"), Text(r, "engine")),
            r => scale * Number(r, "seconds"));
        if (rows.Count == 0)
        {
            return;
        }

        output.WriteLine($"### {title}");
        output.WriteLine();
        output.WriteLine($"| Model | {string.Join(" | ", Study.Engines)} |");
        output.WriteLine("| --- | ---: | ---: | ---: |");
        foreach (var model in Models.Names.Where(m => rows.Contains((m, "axiotypic"))))
        {
            var cells = Study.Engines.Select(e => Invariant($"{Middle(rows[(model, e)]):G3}"));
            output.WriteLine($"| {model} | {string.Join(" | ", cells)} |");
        }

        output.WriteLine();
    }

    private static double Middle(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return (sorted[sorted.Length / 2] + sorted[(sorted.Length - 1) / 2]) / 2;
    }

    private static string Text(JsonElement row, string name) =>
        row.TryGetProperty(name, out var value) ? value.GetString()! : "";

    private static double Number(JsonElement row, string name) => row.GetProperty(name).GetDouble();

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
