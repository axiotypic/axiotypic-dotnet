// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace DiagnosisTrial;

/// <summary>Turns the CSV files into the tables of the README.</summary>
internal static class Tables
{
    internal static void Write(string folder, TextWriter output)
    {
        foreach (var file in new[] { "known.csv", "unseen.csv" })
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
