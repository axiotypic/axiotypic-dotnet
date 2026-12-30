// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Statistics.Bayesian.Comparison;

// Writes the tables of Results.md from the recorded rows, without running a fit.
internal static class Report
{
    private sealed record Part(string Operation, int Count, double Forward, double Backward)
    {
        internal double Time => Forward + Backward;
    }

    private sealed record Gradient(string Kind, string Model, int Coordinates, int Rows, double Evaluate, double[] EvaluateRange,
        double Profiled, Part[] Operations);

    private sealed record Spread(string Kind, string Model, string Form, int Coordinates, Dictionary<string, double> Given);

    internal static void Write(string gradients, string fits)
    {
        var profiles = Read<Gradient>(gradients, "profile");
        var others = Read<Gradient>(gradients, "nutpie gradient").ToLookup(row => (row.Model, row.Coordinates));
        Start("One gradient",
            "Model", ">Parameters", ">Rows", ">Axiotypic (µs)", ">nutpie (µs)", ">Ratio",
            "Operations that take at least 80%");
        foreach (var row in profiles)
        {
            var other = others[(row.Model, row.Coordinates)].Single().Evaluate;
            var named = new List<string>();
            var share = 0.0;
            foreach (var part in row.Operations.OrderByDescending(part => part.Time))
            {
                named.Add($"{part.Operation} {Percent(part.Time / row.Profiled)}");
                share += part.Time / row.Profiled;
                if (share >= 0.8)
                {
                    break;
                }
            }

            Console.WriteLine($"| `{row.Model}` | {row.Coordinates:N0} | {row.Rows:N0} | {row.Evaluate:N0} | {other:N0} | "
                + $"{row.Evaluate / other:F1} | {string.Join(", ", named)} |");
        }

        var all = Read<FitRow>(fits, "fit");
        Start("Fits",
            "Model", ">Parameters", "Sampler", "Form", ">Warm-up", ">Draws", ">Seed", ">Time (s)", ">Steps per warm-up iteration",
            ">Steps per draw", ">R-hat", ">Bulk ESS", "Smallest for", ">Tail ESS", ">Divergences",
            ">ESS per 1,000 retained gradients", ">ESS per 1,000 gradients", "Result");
        // The unit-mass arm of the warm-up trial repeats fits that the table already holds. Other work ran during that trial, so
        // its times mean nothing.
        foreach (var fit in all.Where(fit => !fit.Mode.EndsWith("unit", StringComparison.Ordinal)))
        {
            var time = fit.Mode.Contains("first mass", StringComparison.Ordinal) ? "" : $"{fit.Seconds:F1}";
            var bulk = fit.Main.Values.Min(m => m.Bulk);
            var warmup = fit.Warmup == 0 ? "" : $"{(double)fit.WarmupSteps / fit.Warmup / fit.Chains.Length:F0}";
            Console.WriteLine($"| `{fit.Model}` | {fit.Coordinates:N0} | {Sampler(fit)} | {fit.Form} | {fit.Warmup:N0} | {fit.Draws:N0} | {fit.Seed} | {time} | "
                + $"{warmup} | {(double)fit.Steps / fit.Draws / fit.Chains.Length:F0} | {fit.Main.Values.Max(m => m.RHat):F3} | "
                + $"{bulk:F0} | `{fit.Main.MinBy(pair => pair.Value.Bulk).Key}` | {fit.Main.Values.Min(m => m.Tail):F0} | {fit.Chains.Sum(c => c.Divergences)} | "
                + $"{1000 * bulk / fit.Steps:F2} | {1000 * bulk / (fit.WarmupSteps + fit.Steps):F2} | "
                + $"{(fit.Failures.Count == 0 ? "Passed" : "Failed: " + string.Join(", ", fit.Failures))} |");
        }

        WriteForms(all);
        WriteSpread(Read<Spread>(gradients, "spread"), all);
        // A curve does not record the length of its fit, and one seed can have fits of two lengths. The final step tells them apart.
        var chains = all.Where(fit => fit.Engine == "Axiotypic")
            .SelectMany(fit => fit.Chains.Select((chain, index) => (Fit: fit, Chain: chain, Index: index)))
            .ToDictionary(item => (item.Fit.Model, item.Fit.Coordinates, item.Fit.Form, item.Fit.Mode, item.Fit.Seed, item.Index, item.Chain.Step));
        var curves = Read<CurveRow>(fits, "curve")
            .Select(curve => (Curve: curve, Own: chains[(curve.Model, curve.Coordinates, curve.Form, curve.Mode, curve.Seed, curve.Chain, curve.Step)]))
            .ToList();
        Start("Steps by group of fits",
            "Model", ">Parameters", "Form", "Mass", ">Warm-up", ">Draws", ">Chains", "Acceptance, range",
            ">Step that meets the target / final step, geometric mean", "Range",
            ">Steps per draw at the final step", ">At the target", ">Trial transitions", ">Divergences at the final step", ">Divergences at the target");
        foreach (var group in curves.GroupBy(row => (row.Curve.Model, row.Curve.Coordinates, row.Curve.Form, row.Curve.Mode, row.Own.Fit.Warmup, row.Own.Fit.Draws)))
        {
            double[] ratios = [.. group.Select(row => row.Curve.TargetStep / row.Curve.Step)];
            Console.WriteLine($"| `{group.Key.Model}` | {group.Key.Coordinates:N0} | {group.Key.Form} | {group.Key.Mode} | "
                + $"{group.Key.Warmup:N0} | {group.Key.Draws:N0} | {ratios.Length} | "
                + $"{group.Min(row => row.Own.Chain.Acceptance):F3}–{group.Max(row => row.Own.Chain.Acceptance):F3} | "
                + $"{Math.Exp(ratios.Average(Math.Log)):F2} | {ratios.Min():F2}–{ratios.Max():F2} | "
                + $"{group.Average(row => row.Curve.Points.Single(p => p.Step == row.Curve.Step).StepsPerDraw):F0} | "
                + $"{group.Average(row => row.Curve.AtTarget.StepsPerDraw):F0} | {ratios.Length * StepCurve.Transitions} | "
                + $"{group.Sum(row => row.Curve.Points.Single(p => p.Step == row.Curve.Step).Divergences)} | "
                + $"{group.Sum(row => row.Curve.AtTarget.Divergences)} |");
        }

        Start("Low-rank corrections", "Model", ">Parameters", ">Warm-up", ">Draws", ">Seed", "Rank in each chain while it kept draws");
        foreach (var fit in all.Where(fit => fit.Chains[0].Rank is not null))
        {
            Console.WriteLine($"| `{fit.Model}` | {fit.Coordinates:N0} | {fit.Warmup:N0} | {fit.Draws:N0} | {fit.Seed} | "
                + $"{string.Join(", ", fit.Chains.Select(chain => chain.Rank))} |");
        }

        Start("Longer final windows",
            "Model", "Form", "Mass", ">Warm-up", ">Chains", ">Updates",
            ">Tuned step / step that meets the target, geometric mean", ">Spread of the log ratio");
        foreach (var group in curves.Where(row => row.Curve.LongerWindows.Count > 0)
            .GroupBy(row => (row.Curve.Model, row.Curve.Form, row.Curve.Mode, row.Own.Fit.Warmup), row => row.Curve))
        {
            foreach (var updates in group.First().LongerWindows.Keys)
            {
                double[] logs = [.. group.Select(curve => Math.Log(curve.LongerWindows[updates] / curve.TargetStep))];
                Console.WriteLine($"| `{group.Key.Model}` | {group.Key.Form} | {group.Key.Mode} | {group.Key.Warmup:N0} | {logs.Length} | {updates} | "
                    + $"{Math.Exp(logs.Average()):F2} | {Fits.Deviation(logs):F2} |");
            }
        }

        WriteWarmup(Read<WarmupRow>(fits, "warmup"));
        Start("Every chain",
            "Model", ">Parameters", "Form", "Mass", ">Warm-up", ">Draws", ">Seed", ">Chain", ">Final step", ">Acceptance",
            ">Steps per draw", ">Step that meets the target", ">Ratio", ">Steps per draw there");
        foreach (var (curve, own) in curves)
        {
            Console.WriteLine($"| `{curve.Model}` | {curve.Coordinates:N0} | {curve.Form} | {curve.Mode} | "
                + $"{own.Fit.Warmup:N0} | {own.Fit.Draws:N0} | {curve.Seed} | {curve.Chain} | "
                + $"{curve.Step:F4} | {own.Chain.Acceptance:F3} | {own.Chain.StepsPerDraw:F0} | {curve.TargetStep:F4} | "
                + $"{curve.TargetStep / curve.Step:F2} | {curve.AtTarget.StepsPerDraw:F0} |");
        }
    }

    // Compares each form or mass with the standard normal form and the position mass, for the seeds that have both fits.
    private static void WriteForms(List<FitRow> fits)
    {
        var control = fits.Where(fit => fit is { Form: "standard", Mode: "Position" })
            .ToDictionary(fit => (fit.Model, fit.Coordinates, fit.Warmup, fit.Draws, fit.Seed));
        Start("Forms and masses",
            "Model", ">Parameters", "Form", "Mass", ">Warm-up", ">Draws", ">Seeds", ">Passed", ">Passed by the control",
            ">Bulk ESS per retained gradient / control, geometric mean",
            ">Bulk ESS per gradient / control, geometric mean");
        foreach (var group in fits.Where(fit => fit.Engine == "Axiotypic" && fit.Warmup > 0 && fit is not { Form: "standard", Mode: "Position" or "Position, first mass: unit" })
            .Where(fit => control.ContainsKey((fit.Model, fit.Coordinates, fit.Warmup, fit.Draws, fit.Seed)))
            .GroupBy(fit => (fit.Model, fit.Coordinates, fit.Form, fit.Mode, fit.Warmup, fit.Draws)))
        {
            FitRow[] controls = [.. group.Select(fit => control[(fit.Model, fit.Coordinates, fit.Warmup, fit.Draws, fit.Seed)])];
            var retained = group.Zip(controls, (a, b) => Math.Log(Rate(a, a.Steps) / Rate(b, b.Steps))).Average();
            var total = group.Zip(controls, (a, b) => Math.Log(Rate(a, a.WarmupSteps + a.Steps) / Rate(b, b.WarmupSteps + b.Steps))).Average();
            Console.WriteLine($"| `{group.Key.Model}` | {group.Key.Coordinates:N0} | {group.Key.Form} | {group.Key.Mode} | "
                + $"{group.Key.Warmup:N0} | {group.Key.Draws:N0} | {controls.Length} | "
                + $"{group.Count(fit => fit.Failures.Count == 0)} | {controls.Count(fit => fit.Failures.Count == 0)} | "
                + $"{Math.Exp(retained):F2} | {Math.Exp(total):F2} |");
        }

        static double Rate(FitRow fit, long gradients) => fit.Main.Values.Min(m => m.Bulk) / gradients;
    }

    // The parameter whose posterior is widest next to its spread when every other parameter is known. The posterior comes from
    // the first seed. A fit that mixes badly can understate it.
    private static void WriteSpread(List<Spread> spreads, List<FitRow> fits)
    {
        Start("Spread and steps", "Model", ">Parameters", "Form", "Parameter", ">Posterior standard deviation",
            ">Standard deviation given all others", ">Ratio", ">Steps per draw, mean over seeds");
        foreach (var row in spreads)
        {
            var own = fits.Where(fit => fit.Mode == "Position" && (fit.Model, fit.Form, fit.Coordinates) == (row.Model, row.Form, row.Coordinates)).ToArray();
            if (own.Length == 0)
            {
                continue;
            }

            own = [.. own.Where(fit => (fit.Warmup, fit.Draws) == (own[0].Warmup, own[0].Draws))];

            // The curvature belongs to the coordinates that the form samples, so the spread must too.
            var (name, spread) = own[0].Main.Select(pair => (pair.Key, Spread: own[0].Sampled?.GetValueOrDefault(pair.Key, pair.Value.Deviation) ?? pair.Value.Deviation))
                .MaxBy(pair => pair.Spread / row.Given[pair.Key]);
            Console.WriteLine($"| `{row.Model}` | {row.Coordinates:N0} | {row.Form} | `{name}` | {spread:G2} | {row.Given[name]:G2} | "
                + $"{spread / row.Given[name]:F1} | {own.Average(fit => (double)fit.Steps / fit.Draws / fit.Chains.Length):F0} |");
        }
    }

    // The mean over chains of the gradients in each stage of warm-up.
    private static void WriteWarmup(List<WarmupRow> rows)
    {
        Start("Gradients in warm-up", "Model", ">Parameters", ">Seed", "First mass", "Stage ends", "Gradients for each iteration",
            ">Gradients for each chain", ">Share before the first new mass");
        foreach (var group in rows.GroupBy(row => (row.Model, row.Coordinates, row.Seed, row.FirstMass)))
        {
            var ends = group.First().StageEnds;
            var means = ends.Select((_, stage) => group.Average(row => row.Gradients[stage])).ToArray();
            var rates = means.Select((mean, stage) => $"{mean / (ends[stage] - (stage == 0 ? 0 : ends[stage - 1])):F0}");
            Console.WriteLine($"| `{group.Key.Model}` | {group.Key.Coordinates:N0} | {group.Key.Seed} | {group.Key.FirstMass} | "
                + $"{string.Join(", ", ends)} | {string.Join(", ", rates)} | {means.Sum():N0} | {Percent(means[0] / means.Sum())} |");
        }
    }

    private static string Percent(double share) => $"{100 * share:F0}%";

    // A column whose name starts with ">" holds numbers and aligns to the right.
    private static void Start(string title, params string[] columns)
    {
        Console.WriteLine($"\n## {title}\n");
        Console.WriteLine($"| {string.Join(" | ", columns.Select(column => column.TrimStart('>')))} |");
        Console.WriteLine($"| {string.Join(" | ", columns.Select(column => column[0] == '>' ? "---:" : "---"))} |");
    }

    private static string Sampler(FitRow fit) => fit.Mode switch
    {
        _ when fit.Engine != "Axiotypic" => fit.Mode,
        "Position" => "Axiotypic",
        "Position, step at target" => "Axiotypic, step at target",
        _ => $"Axiotypic, {fit.Mode}",
    };

    private static List<T> Read<T>(string path, string kind) => [.. File.ReadLines(path)
        .Where(line => line.Contains($"\"Kind\":\"{kind}\"", StringComparison.Ordinal) || line.Contains($"\"Kind\": \"{kind}\"", StringComparison.Ordinal))
        .Select(line => JsonSerializer.Deserialize<T>(line, Fits.Json)!)];
}
