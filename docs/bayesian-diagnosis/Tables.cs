// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace DiagnosisTrial;

/// <summary>Turns the CSV files into the tables of the README.</summary>
internal static class Tables
{
    private static readonly string[] s_faults = ["known.csv", "unseen.csv", "published.csv"];

    internal static void Write(string folder, TextWriter output)
    {
        foreach (var file in s_faults)
        {
            output.WriteLine($"\n| {file} | Variant | Passed | ESS per 1,000 gradients | Causes named |\n| --- | --- | --- | --- | --- |");
            foreach (var g in Read(folder, file).GroupBy(r => (r["case"], r["variant"])))
            {
                var causes = g.GroupBy(r => r["causes"]).OrderByDescending(c => c.Count()).Select(c => $"{c.Key} {c.Count()}");
                output.WriteLine($"| {g.Key.Item1} | {g.Key.Item2} | {Passed(g)} | {Median(g, "essPerThousandGradients")} | {string.Join(", ", causes)} |");
            }
        }

        foreach (var file in new[] { "forms-first.csv", "forms-fresh.csv" })
        {
            var pairs = Read(folder, file).GroupBy(r => (r["groups"], r["rowsPerGroup"], r["seed"]))
                .Select(p => (p.Key, Centered: p.Single(r => r["form"] == "centered"), Other: p.Single(r => r["form"] == "noncentered"))).ToArray();
            output.WriteLine($"\n| {file}: groups | Rows per group | Data share | Centered passed | Noncentered passed | Centered ESS / noncentered ESS |");
            output.WriteLine("| --- | --- | --- | --- | --- | --- |");
            foreach (var g in pairs.GroupBy(p => (p.Key.Item1, p.Key.Item2)))
            {
                var ratio = Middle(g.Select(p => Efficiency(p.Centered) / Efficiency(p.Other)));
                output.WriteLine($"| {g.Key.Item1} | {g.Key.Item2} | {Median(g.Select(p => p.Other), "dataShare")} | {Passed(g.Select(p => p.Centered))} | {Passed(g.Select(p => p.Other))} | {Text(ratio)} |");
            }

            output.WriteLine($"\n| {file}: center above a share of | Faster form chosen | Mean efficiency kept | Lowest efficiency kept |\n| --- | --- | --- | --- |");
            foreach (var cut in new[] { 0.0, 0.5, 0.6, 0.7, 0.8, 0.9, 1.01 })
            {
                var kept = pairs.Select(p => Efficiency(Value(p.Other, "dataShare") > cut ? p.Centered : p.Other)
                    / Math.Max(Efficiency(p.Centered), Efficiency(p.Other))).ToArray();
                output.WriteLine($"| {Text(cut)} | {kept.Count(k => k == 1)} of {kept.Length} | {Text(kept.Average())} | {Text(kept.Min())} |");
            }

            foreach (var both in new[] { true, false })
            {
                var gaps = pairs.Where(p => (p.Centered["passed"] == "1" && p.Other["passed"] == "1") == both).Select(p =>
                    (Value(p.Centered, "scaleMean") - Value(p.Other, "scaleMean"))
                    / double.Hypot(Value(p.Centered, "scaleError"), Value(p.Other, "scaleError"))).ToArray();
                output.WriteLine($"\n{(both ? "Both forms passed" : "A form failed")} in {gaps.Length} pairs. Gap in the mean of tau, in standard errors: "
                    + $"root mean square {Text(Math.Sqrt(gaps.Average(z => z * z)))}, largest {Text(gaps.Max(Math.Abs))}.");
            }
        }

        // A pilot raises an alarm for any divergence or depth limit hit, or an R-hat above 1.1. Its few draws rule out the usual limits.
        var full = s_faults.SelectMany(f => Read(folder, f)).ToDictionary(r => (r["case"], r["variant"], r["seed"]));
        var joined = Read(folder, "pilot.csv").Select(p => (Pilot: p, Full: full[(p["case"], p["variant"], p["seed"])])).ToArray();
        output.WriteLine("\n| pilot.csv: full fit | Fits | Pilot raised an alarm | Same causes named |\n| --- | --- | --- | --- |");
        foreach (var g in joined.GroupBy(p => p.Full["passed"]))
        {
            output.WriteLine($"| {(g.Key == "1" ? "Passed" : "Failed")} | {g.Count()} | {g.Count(p => Alarm(p.Pilot))} | {(g.Key == "1" ? "" : g.Count(p => p.Pilot["causes"] == p.Full["causes"]))} |");
        }

        foreach (var g in joined.Where(p => p.Full["passed"] == "0" && !Alarm(p.Pilot) || p.Full["passed"] == "1" && Alarm(p.Pilot))
            .GroupBy(p => (p.Full["passed"], p.Full["case"], p.Full["variant"])))
        {
            output.WriteLine($"{(g.Key.Item1 == "1" ? "False alarm" : "Missed")}: {g.Key.Item2} {g.Key.Item3} {g.Count()}");
        }

        output.WriteLine("\n| chains.csv | Failed | R-hat above 1.1 | Names | Lowest and highest gap | Passed on simulated data |\n| --- | --- | --- | --- | --- | --- |");
        foreach (var g in Read(folder, "chains.csv").GroupBy(r => r["case"]))
        {
            var apart = g.Where(r => Value(r, "rhat") >= 1.1).ToArray();
            var names = apart.GroupBy(r => r["name"]).OrderByDescending(c => c.Count()).Select(c => $"{c.Key} {c.Count()}");
            var twins = g.Where(r => r["twinPassed"] != "NaN").ToArray();
            output.WriteLine($"| {g.Key} | {g.Count(r => r["passed"] == "0")} of {g.Count()} | {apart.Length} | {string.Join(", ", names)} | "
                + (apart.Length == 0 ? "" : $"{Text(apart.Min(r => Value(r, "gap")))} to {Text(apart.Max(r => Value(r, "gap")))}") + $" | {(twins.Length == 0 ? "" : $"{twins.Count(r => r["twinPassed"] == "1")} of {twins.Length}")} |");
        }

        output.WriteLine("\n| golf.csv | Starts | Passed | Gap above 20 |\n| --- | --- | --- | --- |");
        foreach (var g in Read(folder, "golf.csv").GroupBy(r => (r["data"], r["starts"])))
        {
            output.WriteLine($"| {g.Key.Item1} | {g.Key.Item2} | {Passed(g)} | {g.Count(r => Value(r, "gap") > 20)} |");
        }

        output.WriteLine("\n| Rows per group | Form | Passed | Steps per draw |\n| --- | --- | --- | --- |");
        foreach (var g in Read(folder, "library.csv").GroupBy(r => (r["rowsPerGroup"], r["form"])))
        {
            output.WriteLine($"| {g.Key.Item1} | {g.Key.Item2} | {Passed(g)} | {Median(g, "stepsPerDraw")} |");
        }

        output.WriteLine("\n| Candidates | Estimated gain | Gain on new rows | Best beat the baseline | Gain above 2 standard errors | Worse on new rows |");
        output.WriteLine("| --- | --- | --- | --- | --- | --- |");
        foreach (var g in Read(folder, "selection.csv").GroupBy(r => r["candidates"]))
        {
            output.WriteLine($"| {g.Key} | {Mean(g, "estimatedGain")} | {Mean(g, "gainOnNewRows")} | {g.Count(r => Value(r, "estimatedGain") > 0)} of {g.Count()} | "
                + $"{g.Count(r => Value(r, "estimatedGain") > 2 * Value(r, "estimatedGainError"))} | {g.Count(r => Value(r, "gainOnNewRows") < 0)} |");
        }
    }

    private static Dictionary<string, string>[] Read(string folder, string file)
    {
        var lines = File.ReadAllLines(Path.Combine(folder, file));
        var names = lines[0].Split(',');
        return [.. lines[1..].Select(l => names.Zip(l.Split(',')).ToDictionary(p => p.First, p => p.Second))];
    }

    private static bool Alarm(Dictionary<string, string> row) => row["divergences"] != "0" || row["depthHits"] != "0" || Value(row, "rhat") > 1.1;

    private static double Value(Dictionary<string, string> row, string name) => double.Parse(row[name], CultureInfo.InvariantCulture);
    private static double Efficiency(Dictionary<string, string> row) => Value(row, "essPerThousandGradients");
    private static string Text(double v) => v.ToString("G3", CultureInfo.InvariantCulture);
    private static string Passed(IEnumerable<Dictionary<string, string>> rows)
    {
        var passed = rows.Select(r => r["passed"] == "1").ToArray();
        return $"{passed.Count(p => p)} of {passed.Length}";
    }

    private static string Median(IEnumerable<Dictionary<string, string>> rows, string name) => Text(Middle(rows.Select(r => Value(r, name))));

    private static string Mean(IEnumerable<Dictionary<string, string>> rows, string name)
    {
        var v = rows.Select(r => Value(r, name)).ToArray();
        var mean = v.Average();
        var error = Math.Sqrt(v.Sum(a => (a - mean) * (a - mean)) / (v.Length - 1) / v.Length);
        return string.Create(CultureInfo.InvariantCulture, $"{mean:F2} ± {error:F2}");
    }

    private static double Middle(IEnumerable<double> values)
    {
        var v = values.Order().ToArray();
        return (v[(v.Length - 1) / 2] + v[v.Length / 2]) / 2;
    }
}
