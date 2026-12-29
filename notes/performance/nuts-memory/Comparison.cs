// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;

namespace NutsMemory;

internal static class Comparison
{
    internal const string Measurements = "ms1,ms2,ms3,cpuMs,allocatedBytes,gen0,gen1,gen2," +
        "rawBytes,projectionBytes,projectedRss,steps,warmDiv,div,depth,minBfmi,maxRhat,minBulk,minTail,digest";

    internal static void Run(string current, string alternate, string output, string study)
    {
        if (File.ReadAllBytes(Library(current)).AsSpan().SequenceEqual(File.ReadAllBytes(Library(alternate))))
        {
            throw new ArgumentException("Both builds use the same sampler.", nameof(alternate));
        }

        var seeds = study switch { "smoke" => 1, "sizes" => 2, _ => 4 };
        string[] models = study switch
        {
            "allowance" => [.. Limits.Models, "normal-32768"],
            "sizes" => ["normal-1", "grid", "normal-8", "groups", "schools", "normal-32", "normal-128", "normal-256",
                "normal-512", "normal-1024", "normal-2048", "normal-4096", "normal-8192", "normal-21846"],
            _ => ["groups", "wide", "grid"],
        };
        (string Build, string Assembly, int Workers)[] configurations = study switch
        {
            "allowance" => [("oneMiB", current, 4), ("sixteenStates", alternate, 4)],
            "sizes" => [("baseline", current, 4), ("bounded", alternate, 4)],
            _ => [("current", current, 1), ("reuse", alternate, 1), ("reuse", alternate, 4), ("current", current, 4)],
        };
        using var log = new StreamWriter(File.Open(output, FileMode.CreateNew, FileAccess.Write)) { AutoFlush = true };
        log.WriteLine("model,seed,order,build,workers,peakBytes," + Measurements);
        for (var seed = 1; seed <= seeds; seed++)
        {
            foreach (var name in models)
            {
                string? expected = null;
                for (var order = 0; order < configurations.Length; order++)
                {
                    // Rotate each configuration through each position once per complete set of seeds.
                    var (build, assembly, workers) = configurations[(seed - 1 + order) % configurations.Length];
                    var fields = Measure(assembly, name, workers, seed);
                    var digest = fields[(fields.AsSpan().LastIndexOf(',') + 1)..];
                    expected ??= digest;
                    if (digest != expected)
                    {
                        throw new InvalidOperationException($"Draws or diagnostics differ for {name}, seed {seed}.");
                    }

                    log.WriteLine($"{name},{seed},{order},{build},{workers},{fields}");
                    Console.WriteLine($"{name} seed {seed}, {build} with {workers} worker(s)");
                }
            }
        }

        static string Library(string path) => Path.Combine(Path.GetDirectoryName(path)!, "Axiotypic.Statistics.Bayesian.dll");
    }

    internal static string Measure(string assembly, string name, int workers, int seed, int? limitKiB = null)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            ArgumentList = { assembly, "trial", name, workers.ToString(CultureInfo.InvariantCulture),
                seed.ToString(CultureInfo.InvariantCulture) },
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
        };
        if (limitKiB is int limit)
        {
            start.ArgumentList.Add(limit.ToString(CultureInfo.InvariantCulture));
        }

        using var child = Process.Start(start) ?? throw new InvalidOperationException("Could not start trial.");
        if (child.StandardOutput.ReadLine() != "R")
        {
            throw new InvalidOperationException("Trial did not complete warm-up.");
        }

        // Keep the monitor's allocations out of the child. The child waits at each boundary.
        child.StandardInput.WriteLine("sample");
        var finished = child.StandardOutput.ReadLineAsync();
        long peak = 0;
        do
        {
            child.Refresh();
            peak = Math.Max(peak, child.WorkingSet64);
        }
        while (!finished.Wait(5));

        if (finished.Result != "D" || peak == 0)
        {
            throw new InvalidOperationException("Could not measure the sampling process.");
        }

        child.StandardInput.WriteLine("project");
        var result = child.StandardOutput.ReadLine();
        child.WaitForExit();
        return child.ExitCode == 0 && result is not null
            ? $"{peak},{result}" : throw new InvalidOperationException("Trial failed.");
    }
}
