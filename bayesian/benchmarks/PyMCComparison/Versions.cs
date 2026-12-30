
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Axiotypic.Statistics.Bayesian.PyMCComparison;

/// <summary>
/// Times the library of an older commit against the one in this checkout. The two take turns on the same machine, so a
/// slow spell falls on both. Both use the data, models and timing code of this checkout.
/// </summary>
internal static class Versions
{
    internal static readonly string[] Parts = ["gradients", "fits"];

    // Shorter than the fits of the comparison with PyMC, because the time goes to many pairs instead.
    private static readonly Settings s_fit = new(500, 500, 0.9);

    /// <summary>
    /// Writes a table of new divided by old. Returns 1 when a model is slower or its gradients differ, and 2 when there is
    /// no such commit.
    /// </summary>
    internal static int Compare(string directory, string commit, string[] parts, string[] models, int pairs, double limit,
        TextWriter output)
    {
        var root = Run("git", ["-C", directory, "rev-parse", "--show-toplevel"]);
        if (Machine.Output("git", "-C", root, "rev-parse", "--quiet", "--verify", "--end-of-options", commit + "^{commit}")
            is not { Length: > 12 } hash)
        {
            Console.Error.WriteLine($"Git has no commit '{commit}' here. Fetch it, or check the name.");
            return 2;
        }

        var old = hash[..12];
        var temp = Directory.CreateTempSubdirectory("versions-");
        try
        {
            Console.Error.WriteLine($"Building {old}.");
            var program = Build(root, directory, old, temp.FullName);
            var data = Path.Combine(temp.FullName, "data.json");
            File.WriteAllText(data, JsonSerializer.Serialize(Datasets.Create(directory)));

            output.WriteLine(Invariant($"### {old} and {Machine.Commit(directory)}"));
            output.WriteLine();
            output.WriteLine(Invariant($"{Machine.Name()}, {Environment.ProcessorCount} processors, {RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture}, {RuntimeInformation.FrameworkDescription}. {pairs} pairs of processes for each model."));
            output.WriteLine();
            output.WriteLine("Each cell is new divided by old: the median over the pairs, and an interval for it. Above 1, the new code is slower.");
            output.WriteLine();
            output.WriteLine("| Model | Time per gradient | Time per step of a fit | Steps per effective draw |");
            output.WriteLine("| --- | --- | --- | --- |");
            var failures = new List<string>();
            foreach (var model in models)
            {
                var ratios = Measure(model, data, program, parts, pairs);
                if (ratios is null)
                {
                    failures.Add($"{model} (different gradients)");
                    output.WriteLine($"| {model} | different gradients | | |");
                    continue;
                }

                var cells = ratios.Select(r => r.Values.Count == 0 ? null : Judgment.Of(r.Values, limit)).ToArray();
                output.WriteLine($"| {model} | {string.Join(" | ", cells.Select(Cell))} |");
                failures.AddRange(ratios.Zip(cells).Where(p => p.Second?.Verdict == Verdict.Slower)
                    .Select(p => $"{model} ({p.First.Name})"));
            }

            output.WriteLine();
            output.WriteLine(Invariant($"**Slower** means that the whole interval is above the limit of {limit:0.0##}, and *unclear* that the interval contains it."));
            output.WriteLine();
            output.WriteLine(failures is [] ? "No model is slower beyond the limit." : $"Failed: {string.Join(", ", failures)}.");
            return failures is [] ? 0 : 1;
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    /// <summary>Builds the program with the source of this checkout and the library of the commit. Returns its path.</summary>
    private static string Build(string root, string directory, string commit, string temp)
    {
        var (archive, tree, build) = (Path.Combine(temp, "old.zip"), Path.Combine(temp, "old"), Path.Combine(temp, "build"));
        // Read the commit from Git and not from the checkout, which can hold edits.
        Run("git", ["-C", root, "-c", "core.autocrlf=false", "archive", "--format=zip", "--output", archive, commit]);
        ZipFile.ExtractToDirectory(archive, tree);
        var folder = Path.Combine(tree, Path.GetRelativePath(root, directory));
        Directory.CreateDirectory(folder);
        foreach (var file in Directory.EnumerateFiles(directory, "*.cs"))
        {
            File.Copy(file, Path.Combine(folder, Path.GetFileName(file)), overwrite: true);
        }

        // The analyzers do not change the program. The code passed them, or will, in its own checkout.
        Run("dotnet", ["build", Path.Combine(folder, "Compare.cs"), "-c", "Release", "-o", build, "-p:RunAnalyzers=false"]);
        return Path.Combine(build, Path.GetFileName(Environment.ProcessPath!));
    }

    private sealed record Ratios(string Name, List<double> Values);

    /// <summary>Returns the ratios of each column of the table, or null when the two versions disagree on a gradient.</summary>
    private static Ratios[]? Measure(string model, string data, string program, string[] parts, int pairs)
    {
        var reference = new AxiotypicEngine(model, JsonElement.Parse(File.ReadAllText(data)).GetProperty(model));
        var points = reference.Points(8, posterior: false);
        string[] parameters = [.. reference.Parameters.Select(p => p.Name)];
        Ratios[] ratios = [new("time per gradient", []), new("time per step", []), new("steps per effective draw", [])];
        for (var pair = 0; pair < pairs; pair++)
        {
            // New processes for each pair, because the memory layout and the choices of the JIT differ between processes.
            using var old = Start("old", program);
            using var latest = Start("new", Environment.ProcessPath!);
            WorkerEngine[] order = pair % 2 == 0 ? [old, latest] : [latest, old];
            if (pair == 0 && old.Evaluate(points).Zip(latest.Evaluate(points), (a, b) => a.GradientGap(b)).Max() > 1e-8)
            {
                return null;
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

            Console.Error.WriteLine(Invariant($"{model} pair {pair + 1}: {string.Join(", ", ratios.Where(r => r.Values.Count > 0).Select(r => Invariant($"{r.Name} {r.Values[^1]:F3}")))}"));
        }

        return ratios;

        WorkerEngine Start(string name, string path) => new(name, new(path, ["serve", model, data]), parameters);
    }

    private static double Gradient(WorkerEngine[] order, List<Dictionary<string, double[]>> points, WorkerEngine latest)
    {
        // A new process can take 40 times as long for a gradient until the JIT has optimized it, which takes seconds.
        // Continue until the last eight timings of each version are no faster than the ones before.
        const int Recent = 8;
        List<double>[] warmup = [[], []];
        do
        {
            Round(warmup);
        }
        while (warmup[0].Count < 20 || (warmup[0].Count < 200 && warmup.Any(t => t[^Recent..].Min() < 0.95 * t[..^Recent].Min())));

        List<double>[] timings = [[], []];
        for (var i = 0; i < 24; i++)
        {
            Round(timings);
        }

        return Quartile(timings[1]) / Quartile(timings[0]);

        void Round(List<double>[] results)
        {
            // Change the order in each round, so that a steady drift in the speed of the machine cancels.
            foreach (var engine in results[0].Count % 2 == 0 ? order : order.Reverse())
            {
                results[engine == latest ? 1 : 0].Add(engine.GradientSeconds(points, 0.05));
            }
        }
    }

    /// <summary>Fits both versions with the same seeds. A quick model gets up to ten, so that its total time is not tiny.</summary>
    private static (double Time, double Steps) Fit(WorkerEngine[] order, int pair, WorkerEngine latest)
    {
        foreach (var engine in order)
        {
            for (var (seed, seconds) = (1, 0.0); seconds < 1.5; seed++)
            {
                seconds += engine.Fit(seed, new(100, 100, s_fit.Target)).Sampling;
            }
        }

        List<double>[] times = [[], []];
        double[] steps = new double[2], effective = new double[2];
        var total = 0.0;
        for (var i = 0; i < 10 && total < 4; i++)
        {
            foreach (var engine in i % 2 == 0 ? order : order.Reverse())
            {
                var side = engine == latest ? 1 : 0;
                var run = engine.Fit((100 * (pair + 1)) + i, s_fit);
                var tried = run.Steps + run.WarmupSteps;
                total += run.Sampling;
                times[side].Add(run.Sampling / tried);
                steps[side] += tried;
                // This program scores both, so a change to the diagnostics of the library cannot favor one.
                effective[side] += Score.Measure(run.Draws).Bulk;
            }
        }

        return (Quartile(times[1]) / Quartile(times[0]), steps[1] / effective[1] / (steps[0] / effective[0]));
    }

    // Other work on the machine can only add time, so the median moves with it. The minimum depends on one lucky timing.
    private static double Quartile(List<double> values) => values.Order().ElementAt(values.Count / 4);

    private static string Cell(Judgment? judgment) => judgment is null ? ""
        : Invariant($"{judgment.Median:F2} ({judgment.Low:F2} to {judgment.High:F2})") + judgment.Verdict switch
        {
            Verdict.Slower => " **slower**",
            Verdict.Unclear => " *unclear*",
            Verdict.Faster => " faster",
            _ => "",
        };

    private static string Run(string program, string[] arguments)
    {
        var info = new ProcessStartInfo(program, arguments) { RedirectStandardOutput = true, UseShellExecute = false };
        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEnd().Trim();
        process.WaitForExit();
        return process.ExitCode == 0 ? output
            : throw new InvalidOperationException($"'{program} {string.Join(' ', arguments)}' failed.\n{output}");
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
