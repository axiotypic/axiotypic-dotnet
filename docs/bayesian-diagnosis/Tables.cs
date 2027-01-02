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

        // Pairs each change with the original fit of the same dataset. A pass counts as a repair only if the original failed.
        output.WriteLine("\n| Change | Failed first | Repaired | Passed first | Then failed |\n| --- | --- | --- | --- | --- |");
        foreach (var file in s_faults)
        {
            var rows = Read(folder, file);
            var before = rows.Where(r => r["variant"] == "original").ToDictionary(r => (r["case"], r["seed"]), r => r["passed"] == "1");
            var raised = rows.Where(r => r["variant"] == "target-0.99").Select(r => r["case"]).ToHashSet();
            var changes = rows.Where(r => r["variant"] != "original").ToArray();
            foreach (var g in changes.GroupBy(r => r["variant"]).Select(g => (Name: g.Key, Rows: g.ToArray()))
                .Append((Name: "fix, for the cases with target-0.99", Rows: [.. changes.Where(r => r["variant"] == "fix" && raised.Contains(r["case"]))])))
            {
                var failed = g.Rows.Where(r => !before[(r["case"], r["seed"])]).ToArray();
                var passed = g.Rows.Except(failed).ToArray();
                output.WriteLine($"| {file}: {g.Name} | {failed.Length} | {failed.Count(r => r["passed"] == "1")} | {passed.Length} | {passed.Count(r => r["passed"] == "0")} |");
            }
        }

        var allGaps = new List<double>();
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

            static bool Pass(Dictionary<string, string> row) => row["passed"] == "1";
            output.WriteLine($"\n| {file}: center above a share of | Chosen form passed | It failed and the other passed | Faster, of pairs where both passed | Mean efficiency kept | Lowest |");
            output.WriteLine("| --- | --- | --- | --- | --- | --- |");
            foreach (var cut in new[] { 0.0, 0.5, 0.6, 0.7, 0.8, 0.9, 1.01 })
            {
                var chosen = pairs.Select(p => Value(p.Other, "dataShare") > cut ? (This: p.Centered, That: p.Other) : (This: p.Other, That: p.Centered)).ToArray();
                var kept = chosen.Where(p => Pass(p.This) && Pass(p.That)).Select(p => Math.Min(1, Efficiency(p.This) / Efficiency(p.That))).ToArray();
                output.WriteLine($"| {Text(cut)} | {chosen.Count(p => Pass(p.This))} of {chosen.Length} | {chosen.Count(p => !Pass(p.This) && Pass(p.That))} | "
                    + $"{kept.Count(k => k == 1)} of {kept.Length} | {Text(kept.Average())} | {Text(kept.Min())} |");
            }

            output.WriteLine($"\n| {file}: data share | Pairs | Centered passed | Noncentered passed |\n| --- | --- | --- | --- |");
            foreach (var (name, low, high) in new[] { ("Below 0.5", -1.0, 0.5), ("0.5 to 0.9", 0.5, 0.9), ("Above 0.9", 0.9, 1.0) })
            {
                var inside = pairs.Where(p => Value(p.Other, "dataShare") > low && Value(p.Other, "dataShare") <= high).ToArray();
                output.WriteLine($"| {name} | {inside.Length} | {inside.Count(p => Pass(p.Centered))} | {inside.Count(p => Pass(p.Other))} |");
            }

            output.WriteLine($"\nNeither form passed in {pairs.Count(p => !Pass(p.Centered) && !Pass(p.Other))} pairs.");
            var gaps = pairs.Where(p => Pass(p.Centered) && Pass(p.Other)).Select(p => (Value(p.Centered, "scaleMean") - Value(p.Other, "scaleMean"))
                / double.Hypot(Value(p.Centered, "scaleError"), Value(p.Other, "scaleError"))).ToArray();
            output.WriteLine($"Both passed in {gaps.Length}.");
            allGaps.AddRange(gaps);
        }

        output.WriteLine($"Over both files, both forms passed in {allGaps.Count} pairs. Gap in the mean of tau, in standard errors: "
            + $"root mean square {Text(Math.Sqrt(allGaps.Average(z => z * z)))}, largest {Text(allGaps.Max(Math.Abs))}.");

        WriteRule(folder, "forms-rule.csv", ("Groups", "groups"), ("Rows per group", "rowsPerGroup"), output);
        WriteRule(folder, "slopes-rule.csv", ("Slopes", "slopes"), ("Rows", "rows"), output);

        // The first fits are those of slopes-rule.csv, which has the share and the other form.
        var slopes = Read(folder, "slopes-rule.csv").ToDictionary(r => (r["data"], r["slopes"], r["rows"], r["seed"], r["form"]));
        output.WriteLine("\n| slope-repairs.csv: data share | Warnings | Failed | again | target095 | target099 | Values |\n| --- | --- | --- | --- | --- | --- | --- |");
        foreach (var g in Read(folder, "slope-repairs.csv")
            .Select(r => (Row: r, Share: Share(slopes[(r["data"], r["slopes"], r["rows"], r["seed"], "Standardized")]),
                Values: slopes[(r["data"], r["slopes"], r["rows"], r["seed"], "Values")]["passed"]))
            .GroupBy(r => (r.Share, Warnings(r.Row["findings"]))).OrderBy(g => g.Key.Share, StringComparer.Ordinal).ThenBy(g => g.Key.Item2, StringComparer.Ordinal))
        {
            output.WriteLine($"| {g.Key.Share} | {g.Key.Item2} | {g.Count()} | {g.Count(r => r.Row["again"] == "1")} | {g.Count(r => r.Row["target095"] == "1")} | "
                + $"{g.Count(r => r.Row["target099"] == "1")} | {g.Count(r => r.Values == "1")} |");
        }

        output.WriteLine("\n| refits.csv | Failed | Passed on simulated data |\n| --- | --- | --- |");
        foreach (var g in Read(folder, "refits.csv").Where(r => r["twinPassed"] != "NaN").GroupBy(r => r["form"]).OrderBy(g => g.Key))
        {
            output.WriteLine($"| {g.Key} | {g.Count()} | {g.Count(r => r["twinPassed"] == "1")} |");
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

        output.WriteLine("\n| starts.csv: strength | Starts | Passed | Largest R-hat |\n| --- | --- | --- | --- |");
        foreach (var g in Read(folder, "starts.csv").GroupBy(r => (r["strength"], r["starts"])))
        {
            output.WriteLine($"| {g.Key.Item1} | {g.Key.Item2} | {Passed(g)} | {Text(g.Max(r => Value(r, "rhat")))} |");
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

        // One row for each form and kind of warning. Each count is the number of failed fits that passed after one change.
        string[] repairs = ["again", "target095", "target099", "longer", "otherForm"];
        output.WriteLine($"\n| repairs.csv | Warnings | Failed | {string.Join(" | ", repairs)} |\n| --- | --- | --- |{string.Concat(repairs.Select(_ => " --- |"))}");
        foreach (var g in Read(folder, "repairs.csv").GroupBy(r => (r["form"], Warnings(r["findings"]))).OrderBy(g => g.Key))
        {
            output.WriteLine($"| {g.Key.Item1} | {g.Key.Item2} | {g.Count()} | {string.Join(" | ", repairs.Select(c => g.Count(r => r[c] == "1")))} |");
        }

        output.WriteLine("\n| depth.csv | Stopped at the limit of 10 | Passed with 12 | Passed after the intended fix | Steps per draw: 10 | 12 | Fix |");
        output.WriteLine("| --- | --- | --- | --- | --- | --- | --- |");
        foreach (var g in Read(folder, "depth.csv").GroupBy(r => r["case"]))
        {
            var before = g.Where(r => r["variant"] == "original" && Value(r, "depthHits") > 0).ToArray();
            if (before.Length == 0)
            {
                output.WriteLine($"| {g.Key} | 0 of {g.Count() / 3} | | | | | |");
                continue;
            }

            var after = before.Select(b => g.Single(r => r["variant"] == "depth-12" && r["seed"] == b["seed"])).ToArray();
            var mended = before.Select(b => g.Single(r => r["variant"] == "fix" && r["seed"] == b["seed"])).ToArray();
            output.WriteLine($"| {g.Key} | {before.Length} of {g.Count() / 3} | {after.Count(r => r["passed"] == "1")} | {mended.Count(r => r["passed"] == "1")} | "
                + $"{Median(before, "stepsPerDraw")} | {Median(after, "stepsPerDraw")} | {Median(mended, "stepsPerDraw")} |");
        }

        output.WriteLine("\n| Candidates | Estimated gain | Gain on new rows | Best beat the baseline | Gain above 2 standard errors | Worse on new rows |");
        output.WriteLine("| --- | --- | --- | --- | --- | --- |");
        foreach (var g in Read(folder, "selection.csv").GroupBy(r => r["candidates"]))
        {
            output.WriteLine($"| {g.Key} | {Mean(g, "estimatedGain")} | {Mean(g, "gainOnNewRows")} | {g.Count(r => Value(r, "estimatedGain") > 0)} of {g.Count()} | "
                + $"{g.Count(r => Value(r, "estimatedGain") > 2 * Value(r, "estimatedGainError"))} | {g.Count(r => Value(r, "gainOnNewRows") < 0)} |");
        }

        WriteLoop(folder, output);
    }

    // The series of repairs. Work is that of the later fits, divided by the work of the first.
    private static void WriteLoop(string folder, TextWriter output)
    {
        var (forms, crossed, faults) = (Read(folder, "loop-forms.csv"), Read(folder, "loop-crossed.csv"), Read(folder, "loop-faults.csv"));
        output.WriteLine("\n| Series of repairs | Series | First fit failed | Then passed | Work, median | Work, 9 in 10 below |\n| --- | --- | --- | --- | --- | --- |");
        foreach (var g in forms.GroupBy(r => (Slopes: r["case"].StartsWith("independent", StringComparison.Ordinal)
                || r["case"].StartsWith("correlated", StringComparison.Ordinal) || r["case"].StartsWith("yes", StringComparison.Ordinal), Form: r["case"].Split('-')[^1]))
            .Select(g => (Name: $"{(g.Key.Slopes ? "Slopes" : "Groups")}, {g.Key.Form}", Rows: g.ToArray()))
            .Append((Name: "Groups and slopes", Rows: forms))
            .Concat(crossed.Concat(faults).GroupBy(r => r["case"]).Select(g => (Name: g.Key, Rows: g.ToArray())))
            .Append((Name: "The eight faults", Rows: [.. faults.Where(r => r["case"] is "two-modes" or "sign-flip" or "planet" or "two-answers" or "separation" or "two-values"
                or "row-effects" or "exponentials-close")])))
        {
            var failed = g.Rows.Where(r => r["first"] == "0").ToArray();
            double[] work = [.. failed.Select(r => Value(r, "relativeWork")).Order()];
            output.WriteLine($"| {g.Name} | {g.Rows.Length} | {failed.Length} | {failed.Count(r => r["outcome"] == "Passed")} | "
                + (work.Length == 0 ? "| |" : $"{Text(Middle(work))} | {Text(work[work.Length * 9 / 10])} |"));
        }

        output.WriteLine("\n| Agreement | Repaired passes | Differences | Beyond 3 standard errors | Largest |\n| --- | --- | --- | --- | --- |");
        foreach (var (name, rows) in new[] { ("Groups and slopes", forms), ("Crossed groups", crossed), ("Faults", faults) })
        {
            var compared = rows.Where(r => r["outcome"] == "Passed" && r["reference"] == "1").ToArray();
            output.WriteLine($"| {name} | {compared.Length} | {compared.Sum(r => Value(r, "compared"))} | {compared.Sum(r => Value(r, "far"))} | {Text(compared.Max(r => Value(r, "worst")))} |");
        }

        output.WriteLine("\n| loop-peaks.csv | First fit on | Series | Passed on one peak | Passed on both | Region missed, on one peak | Region missed, on both |\n| --- | --- | --- | --- | --- | --- | --- |");
        var peaks = Read(folder, "loop-peaks.csv");
        foreach (var g in peaks.GroupBy(r => (r["case"], Both: !OnOnePeak(r, "firstOrder"))).OrderBy(g => g.Key))
        {
            output.WriteLine($"| {g.Key.Item1} | {(g.Key.Both ? "both peaks" : "one peak")} | {g.Count()} | {Count("Passed", true)} | {Count("Passed", false)} | {Count("RegionMissed", true)} | {Count("RegionMissed", false)} |");
            int Count(string outcome, bool one) => g.Count(r => r["outcome"] == outcome && OnOnePeak(r, "order") == one);
        }

        output.WriteLine("\n| loop-peaks.csv: one ordinary fit | Fits | Passed on one peak | Passed on both |\n| --- | --- | --- | --- |");
        foreach (var g in peaks.GroupBy(r => r["case"]))
        {
            var passed = g.Where(r => r["single"] == "1").ToArray();
            output.WriteLine($"| {g.Key} | {g.Count()} | {passed.Count(r => OnOnePeak(r, "singleOrder"))} | {passed.Count(r => !OnOnePeak(r, "singleOrder"))} |");
        }
    }

    // Swapping the peaks changes nothing, so each peak must have half of the draws.
    private static bool OnOnePeak(Dictionary<string, string> row, string name) => Value(row, name) is < 0.05 or > 0.95;

    // Compares the two forms of the library in one file, in total and within each range of the share.
    private static void WriteRule(string folder, string file, (string Title, string Column) size, (string Title, string Column) rows, TextWriter output)
    {
        // The share comes from the standardized fit, as above. The limits were set before these fits.
        var tested = Read(folder, file).GroupBy(r => (Data: r["data"], Size: r[size.Column], Rows: r[rows.Column], Seed: r["seed"]))
            .Select(p => (p.Key, Values: p.Single(r => r["form"] == "Values"), Other: p.Single(r => r["form"] == "Standardized"))).ToArray();
        foreach (var (title, kind) in new (string, Func<(string Data, string Size, string Rows, string Seed), string>)[]
            { ("Data", k => k.Data), (size.Title, k => k.Size), ("All", _ => "all") })
        {
            output.WriteLine($"\n| {file}: {title} | Data share | Pairs | Values passed | Standardized passed | Neither passed |\n| --- | --- | --- | --- | --- | --- |");
            foreach (var g in tested.GroupBy(p => (Kind: kind(p.Key), Share: Share(p.Other)))
                .OrderBy(g => Array.FindIndex(tested, p => kind(p.Key) == g.Key.Kind)).ThenBy(g => g.Key.Share, StringComparer.Ordinal))
            {
                output.WriteLine($"| {g.Key.Kind} | {g.Key.Share} | {g.Count()} | {g.Count(p => p.Values["passed"] == "1")} | {g.Count(p => p.Other["passed"] == "1")} | "
                    + $"{g.Count(p => p.Values["passed"] == "0" && p.Other["passed"] == "0")} |");
            }
        }

        output.WriteLine($"\n| {file}: {size.Column} | {rows.Title} | Data share | Values passed | Standardized passed |\n| --- | --- | --- | --- | --- |");
        foreach (var g in tested.Where(p => p.Key.Data != "unequal").GroupBy(p => (p.Key.Size, p.Key.Rows)))
        {
            output.WriteLine($"| {g.Key.Size} | {g.Key.Rows} | {Median(g.Select(p => p.Other), "dataShare")} | {Passed(g.Select(p => p.Values))} | {Passed(g.Select(p => p.Other))} |");
        }

        double[] distances = [.. tested.Where(p => p.Values["passed"] == "1" && p.Other["passed"] == "1")
            .Select(p => (Value(p.Values, "scaleMean") - Value(p.Other, "scaleMean")) / double.Hypot(Value(p.Values, "scaleError"), Value(p.Other, "scaleError")))];
        output.WriteLine($"\nBoth forms passed in {distances.Length} pairs. Gap in the mean of tau, in standard errors: "
            + $"root mean square {Text(Math.Sqrt(distances.Average(z => z * z)))}, largest {Text(distances.Max(Math.Abs))}.");
    }

    private static string Share(Dictionary<string, string> row) => Value(row, "dataShare") switch { <= 0.5 => "0.5 or less", <= 0.9 => "0.5 to 0.9", _ => "Above 0.9" };

    private static string Warnings(string findings) => findings == "Divergences" ? "Divergences only"
        : findings.Contains("Divergences", StringComparison.Ordinal) ? "Divergences and others"
        : findings.Contains("Ebfmi", StringComparison.Ordinal) || findings.Contains("Depth", StringComparison.Ordinal) ? "E-BFMI or depth, no divergences" : "Only R-hat or ESS";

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
