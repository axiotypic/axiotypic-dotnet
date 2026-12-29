// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Axiotypic.Numerics.Benchmarks;
using Axiotypic.Statistics.Forecasting;

namespace ConditioningStudy;

/// <summary>Runs each part in fresh processes, one at a time, and prints the medians as Markdown tables.</summary>
internal static class Study
{
    private const int Settings = 10_000;

    internal static void Run(string part, int processes)
    {
        Console.WriteLine($"{RuntimeInformation.FrameworkDescription} {RuntimeInformation.RuntimeIdentifier}, "
            + $"{Environment.ProcessorCount} processors, {VectorBits()}-bit vectors, "
            + $"server GC {GCSettings.IsServerGC}, {processes} processes per case, {DateTime.UtcNow:u}");
        switch (part)
        {
            case "startup":
                Startup(processes);
                break;
            case "settings":
                ManySettings(processes);
                break;
            default:
                Repeated(part, processes);
                break;
        }

        static int VectorBits() => Vector512.IsHardwareAccelerated ? 512 : Vector256.IsHardwareAccelerated ? 256 : 128;
    }

    internal static void Child(string part, string[] options)
    {
        switch (part)
        {
            case "startup":
                First(options[0]);
                break;
            case "settings":
                RunSettings(gaps: options[0] == "gaps");
                break;
            default:
                var weighted = part == "weighted";
                foreach (var works in weighted ? Works.Weighted() : Works.Repeated())
                {
                    foreach (var batch in Works.Measure(works, weighted ? 5 : 9, 1500, weighted ? 1 : 30))
                    {
                        Print(batch.Group, batch.Name, batch.Microseconds, batch.Bytes);
                    }
                }

                break;
        }
    }

    private static void Print(params object[] fields) =>
        Console.WriteLine(string.Join(',', fields.Select(f => Convert.ToString(f, CultureInfo.InvariantCulture))));

    private static (List<string[]> Rows, double Milliseconds) Start(params string[] arguments)
    {
        var info = new ProcessStartInfo(Environment.ProcessPath!, ["child", .. arguments])
        {
            RedirectStandardOutput = true,
        };
        var start = Stopwatch.GetTimestamp();
        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        return process.ExitCode == 0
            ? ([.. output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split(','))], elapsed)
            : throw new InvalidOperationException($"The {arguments[0]} process failed.");
    }

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
    }

    private static string Spread(IReadOnlyCollection<double> values, string format = "N1") =>
        $"{Text(Median(values), format)} ({Text(values.Min(), format)}-{Text(values.Max(), format)})";

    private static string Text(double value, string format) => value.ToString(format, CultureInfo.InvariantCulture);

    // The whole process includes the runtime's start and exit. The first call includes compiling the methods it needs.
    private static void Startup(int processes)
    {
        string[] cases = ["none", "fit", "weighted"];
        var whole = cases.ToDictionary(c => c, _ => new List<double>());
        var first = cases.ToDictionary(c => c, _ => new List<double>());
        for (var i = 0; i < processes; i++)
        {
            for (var j = 0; j < cases.Length; j++)
            {
                var name = cases[(i + j) % cases.Length];
                var (rows, elapsed) = Start("startup", name);
                whole[name].Add(elapsed);
                first[name].Add(double.Parse(rows[0][0], CultureInfo.InvariantCulture));
            }
        }

        Console.Out.WriteLine("| First call at 60 months | Whole process, ms | First call, ms |");
        Console.Out.WriteLine("| --- | ---: | ---: |");
        foreach (var name in cases)
        {
            Console.WriteLine($"| {name} | {Spread(whole[name])} | {Spread(first[name])} |");
        }
    }

    private static void First(string name)
    {
        var history = name == "weighted"
            ? Works.Surprises(60, gaps: false)
            : ConditioningSequence.Readings(60, gaps: false);
        var start = Stopwatch.GetTimestamp();
        object? result = name switch
        {
            "fit" => new LocalLevelForecaster(ConditioningSequence.LevelVariance, 1, 100, 1).Filter(history),
            "weighted" => LocalLevelWeighting.Fit(history),
            _ => null,
        };
        var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        GC.KeepAlive(result);
        Print(elapsed);
    }

    private static void ManySettings(int processes)
    {
        Console.Out.WriteLine("| Case | Run | Seconds | Bytes | GC 0/1/2 | Pause ms | MiB before | Peak MiB |");
        Console.Out.WriteLine("| --- | --- | ---: | ---: | --- | ---: | ---: | ---: |");
        foreach (var gaps in new[] { "whole", "gaps" })
        {
            var rows = Enumerable.Range(0, processes).SelectMany(_ => Start("settings", gaps).Rows).ToArray();
            foreach (var run in new[] { "first", "second" })
            {
                double[] Column(int index) =>
                    [.. rows.Where(r => r[0] == run).Select(r => double.Parse(r[index], CultureInfo.InvariantCulture))];
                var counts = $"{Median(Column(3)):F0}/{Median(Column(4)):F0}/{Median(Column(5)):F0}";
                Console.WriteLine($"| 60 {gaps} | {run} | {Spread(Column(1), "F3")} | {Spread(Column(2), "N0")} | "
                    + $"{counts} | {Spread(Column(6))} | {Spread(Column(7))} | {Spread(Column(8))} |");
            }
        }

        foreach (var gaps in new[] { false, true })
        {
            var known = Works.Surprises(60, gaps).Count(double.IsFinite);
            Console.WriteLine($"Calls per series, {known} readings: {(257 + Settings) * (known - 1)}");
        }
    }

    private static void RunSettings(bool gaps)
    {
        var history = Works.Surprises(60, gaps);
        using var process = Process.GetCurrentProcess();
        LocalLevelMixture mixture = null!;
        foreach (var name in new[] { "first", "second" })
        {
            process.Refresh();
            var peak = process.PeakWorkingSet64;
            var (young, middle, full) = (GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));
            var pause = GC.GetTotalPauseDuration();
            var before = GC.GetTotalAllocatedBytes(precise: true);
            var start = Stopwatch.GetTimestamp();
            mixture = Works.Average(history, Settings);
            var elapsed = Stopwatch.GetElapsedTime(start).TotalSeconds;
            var bytes = GC.GetTotalAllocatedBytes(precise: true) - before;
            pause = GC.GetTotalPauseDuration() - pause;
            (young, middle, full) = (GC.CollectionCount(0) - young, GC.CollectionCount(1) - middle,
                GC.CollectionCount(2) - full);
            process.Refresh();
            Print(name, elapsed, bytes, young, middle, full, pause.TotalMilliseconds, peak / 1048576.0,
                process.PeakWorkingSet64 / 1048576.0);
        }

        Checks.Settings(history, mixture);
    }

    // A difference of medians within one process cancels most of the drift between processes.
    private static void Repeated(string part, int processes)
    {
        var runs = new List<Dictionary<(string Group, string Name), (double Time, double Bytes)>>();
        for (var i = 0; i < processes; i++)
        {
            runs.Add(Start(part).Rows.GroupBy(r => (r[0], r[1])).ToDictionary(g => g.Key, g => (
                Median(g.Select(r => double.Parse(r[2], CultureInfo.InvariantCulture))),
                Median(g.Select(r => double.Parse(r[3], CultureInfo.InvariantCulture))))));
        }

        foreach (var group in runs[0].Keys.Select(k => k.Group).Distinct())
        {
            var perCall = group.StartsWith("stages", StringComparison.Ordinal) ? 60.0 : 1;
            Console.WriteLine($"\n{group}{(perCall > 1 ? ", per update" : "")}\n");
            Console.Out.WriteLine("| Part | Time, us | Share of time | Allocated bytes |");
            Console.Out.WriteLine("| --- | ---: | ---: | ---: |");
            Row("complete", r => r[(group, Works.Complete)]);
            if (perCall == 1)
            {
                Row("conditioning", r => r[(group, Works.Updates)]);
                Row("caller", r => Less(r[(group, Works.Complete)], r[(group, Works.Updates)]));
                continue;
            }

            Row("covariance only", r => r[(group, Works.CovarianceOnly)]);
            Row("sum of its stages", r => r[(group, $"{Axiotypic.Numerics.Conditioning.Stage.Recheck}")]);
            Row("validation", r => r[(group, "Validation")]);
            string[] stages = ["Validation", "Innovation", "Factorization", "Gain", "Covariance", "Recheck"];
            for (var i = 1; i < stages.Length; i++)
            {
                var (previous, stage) = (stages[i - 1], stages[i]);
                Row(stage.ToLowerInvariant(), r => Less(r[(group, stage)], r[(group, previous)]));
            }

            Row("residual and mean", r => Less(Less(r[(group, Works.Complete)], r[(group, Works.CovarianceOnly)]),
                r[(group, Works.Density)]));
            Row("log density", r => r[(group, Works.Density)]);

            void Row(string name,
                Func<Dictionary<(string, string), (double Time, double Bytes)>, (double Time, double Bytes)> value)
            {
                var times = runs.ConvertAll(r => value(r).Time / perCall);
                var shares = runs.ConvertAll(r => 100 * value(r).Time / r[(group, Works.Complete)].Time);
                var bytes = Median(runs.Select(r => value(r).Bytes)) / perCall;
                Console.WriteLine(
                    $"| {name} | {Spread(times, perCall > 1 ? "N3" : "N1")} | {Spread(shares)}% | {bytes:N0} |");
            }
        }
    }

    private static (double Time, double Bytes) Less((double Time, double Bytes) x, (double Time, double Bytes) y) =>
        (x.Time - y.Time, x.Bytes - y.Bytes);
}
