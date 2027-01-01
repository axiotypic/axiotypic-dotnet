
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Benchmarking;

namespace Axiotypic.Statistics.Bayesian.PyMCComparison;

/// <summary>
/// Times the library of an older commit against the one in this checkout. Both use the data, models and timing code of
/// this checkout.
/// </summary>
internal static class Versions
{
    internal static readonly string[] Parts = ["gradients", "fits"];

    // Shorter than the fits of the comparison with PyMC, because the time goes to many pairs instead.
    private static readonly Settings s_fit = new(500, 500, 0.9);

    /// <summary>Writes a table of new divided by old, and returns the exit code: 2 when there is no such commit.</summary>
    internal static int Compare(string directory, string commit, Selection selection, int pairs, double limit, TextWriter output) =>
        OldVersion.Compare(directory, commit, "model", selection.Text("--results"), () => About(directory, pairs), limit, (old, record) =>
        {
            var data = Path.GetTempFileName();
            try
            {
                File.WriteAllText(data, JsonSerializer.Serialize(Datasets.Create(directory)));
                return VersionTable.Write((old.Commit, Machine.Commit(directory)), "model",
                    ["Time per gradient", "Time per step of a fit", "Steps per effective draw"], selection.Names, selection.Parts,
                    pairs, limit, (model, parts, firstPair) => Measure(model, data, old.Program, parts, firstPair, pairs), output,
                    record);
            }
            finally
            {
                File.Delete(data);
            }
        }, output);

    private static Machine About(string directory, int pairs) =>
        Machine.Read(directory, null, Machine.Hash(directory, JsonSerializer.Serialize(Datasets.Create(directory)), "Models.cs"),
            FormattableString.Invariant($"{s_fit.Warmup}/{s_fit.Draws}/{s_fit.Target}"),
            Machine.Hash(directory, "", "Versions.cs", "Engines.cs", "Scoring.cs", "../../../eng/benchmarks/TurnTimer.cs"), pairs);

    /// <summary>Returns the ratios of each column of the table.</summary>
    /// <exception cref="InvalidDataException">The two versions disagree on a gradient, or a sampler did not move.</exception>
    private static Ratios[] Measure(string model, string data, string program, string[] parts, int firstPair, int pairs)
    {
        var reference = new AxiotypicEngine(model, JsonElement.Parse(File.ReadAllText(data)).GetProperty(model));
        var points = reference.Points(8, posterior: false);
        string[] parameters = [.. reference.Parameters.Select(p => p.Name)];
        Ratios[] ratios =
        [
            new("gradients", "time per gradient", []),
            new("fits", "time per step", []),
            // The seeds of one run are too few to tell a real change of this from chance. See the README.
            new("fits", "steps per effective draw", [], CanFail: false),
        ];
        for (var pair = firstPair; pair < firstPair + pairs; pair++)
        {
            // New processes for each pair, because the memory layout and the choices of the JIT differ between processes.
            using var old = Start("old", program);
            using var latest = Start("new", Environment.ProcessPath!);
            WorkerEngine[] order = pair % 2 == 0 ? [old, latest] : [latest, old];
            if (pair == firstPair && old.Evaluate(points).Zip(latest.Evaluate(points), (a, b) => a.GradientGap(b)).Max() > 1e-8)
            {
                throw new InvalidDataException("different gradients");
            }

            if (parts.Contains("gradients"))
            {
                ratios[0].Values.Add(Gradient(order, points, latest));
            }

            if (parts.Contains("fits"))
            {
                var (time, steps) = Fit(order, pair, latest);
                ratios[1].Values.Add(time);
                ratios[2].Values.Add(steps);
            }

            Console.Error.WriteLine(ReportTables.Invariant($"{model} pair {pair + 1}: {string.Join(", ", ratios.Where(r => r.Values.Count > 0).Select(r => ReportTables.Invariant($"{r.Measure} {r.Values[^1]:F3}")))}"));
        }

        return ratios;

        WorkerEngine Start(string name, string path) => new(name, new(path, ["serve", model, data]), parameters);
    }

    private static double Gradient(WorkerEngine[] order, List<Dictionary<string, double[]>> points, WorkerEngine latest)
    {
        var timer = GradientTimer.Of(order, points);
        timer.WarmUp();
        var seconds = timer.Measure();
        return order[1] == latest ? seconds[1] / seconds[0] : seconds[0] / seconds[1];
    }

    /// <summary>Fits both versions with the same seeds. A quick model gets up to ten, so that its total time is not tiny.</summary>
    private static (double Time, double Steps) Fit(WorkerEngine[] order, int pair, WorkerEngine latest)
    {
        foreach (var engine in order)
        {
            for (var (warmup, seconds) = (1, 0.0); seconds < 1.5; warmup++)
            {
                seconds += engine.Fit(warmup, new(100, 100, s_fit.Target)).Sampling;
            }
        }

        List<double>[] times = [[], []];
        double[] steps = new double[2], effective = new double[2];
        var total = 0.0;
        for (var i = 0; i < 10 && total < 4; i++)
        {
            var seed = (100 * (pair + 1)) + i;
            foreach (var engine in i % 2 == 0 ? order : order.Reverse())
            {
                var side = engine == latest ? 1 : 0;
                var run = engine.Fit(seed, s_fit);
                var tried = run.Steps + run.WarmupSteps;
                total += run.Sampling;
                times[side].Add(run.Sampling / tried);
                steps[side] += tried;
                // This program scores both, so a change to the diagnostics of the library cannot favor one.
                effective[side] += Score.Measure(run.Draws).UsableBulk($"the {engine.Name} version with seed {seed}");
            }
        }

        return (TurnTimer.Quartile(times[1]) / TurnTimer.Quartile(times[0]), steps[1] / effective[1] / (steps[0] / effective[0]));
    }
}
