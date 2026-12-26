// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;

namespace FilePerformance;

internal static class Comparison
{
    private static readonly string[] s_modes = ["run", "aot", "jit", "speed", "nopgo", "native", "untiered", "narrow"];
    private static readonly string[] s_cases = ["hierarchy", "nuts", "linear", "logit", "gp", "gradient"];

    internal static void Measure(string root, string profile)
    {
        var (modes, cases) = profile switch
        {
            "observations" => (s_modes, s_cases),
            "scale" => (new[] { "jit", "aot", "native", "run" }, new[] { "large", "long" }),
            "runtime" => (new[] { "jit", "nopgo", "untiered", "norr", "fulljit", "narrow" }, new[] { "gradient" }),
            "repeat" => (new[] { "native", "jit", "aot" },
                new[] { "nuts", "linear", "logit", "gp", "gradient", "hierarchy" }),
            "configuration" => (new[] { "default-run", "run" },
                new[] { "gradient", "linear", "nuts", "hierarchy", "logit", "gp" }),
            "quick" => (new[] { "jit", "aot" }, new[] { "linear", "nuts" }),
            _ => throw new ArgumentException("Unknown measurement profile.", nameof(profile)),
        };

        var folder = Path.Combine(root, "results", profile);
        Directory.CreateDirectory(folder);
        using (var log = File.CreateText(Path.Combine(folder, "samples.csv")))
        {
            Collect(root, folder, modes, cases, log, profile == "scale");
        }

        Results.Summarize(folder, modes, cases, profile == "scale");
    }

    private static void Collect(string root, string folder, string[] modes, string[] cases, StreamWriter log,
        bool freshOnly)
    {
        log.AutoFlush = true;
        log.WriteLine("case,mode,stage,round,batch,ms,setup_ms,first_ms,thread_bytes");
        foreach (var name in cases)
        {
            Console.WriteLine($"{Path.GetFileName(folder)} / {name}");
            for (var round = 0; round < 5; round++)
            {
                foreach (var mode in Order(modes, round))
                {
                    var begin = Stopwatch.GetTimestamp();
                    using var child = Launch(root, mode, name, server: false);
                    var first = Read(child);
                    Finish(child);
                    var elapsed = Stopwatch.GetElapsedTime(begin).TotalMilliseconds;
                    log.WriteLine(FormattableString.Invariant($"{name},{mode},fresh,{round},1,{elapsed:R},{first},"));
                }
            }

            var children = new Dictionary<string, Process>(StringComparer.Ordinal);
            try
            {
                foreach (var mode in modes)
                {
                    var child = Launch(root, mode, name, server: true);
                    children.Add(mode, child);
                    _ = Read(child);
                    Snapshot(folder, name, mode, "first", child);
                }

                if (freshOnly)
                {
                    foreach (var child in children.Values)
                    {
                        child.StandardInput.Close();
                        Finish(child);
                    }

                    continue;
                }

                // One active child at a time. Adapt the batch to roughly 70 ms of work.
                var batches = modes.ToDictionary(m => m, _ => 1, StringComparer.Ordinal);
                var exposure = modes.ToDictionary(m => m, _ => 0.0, StringComparer.Ordinal);
                var warmup = 0;
                while (exposure.Values.Min() < 1500)
                {
                    foreach (var mode in Order(modes, warmup))
                    {
                        if (exposure[mode] >= 1500)
                        {
                            continue;
                        }

                        var count = batches[mode];
                        var ms = Batch(children[mode], log, name, mode, "warmup", warmup, count);
                        exposure[mode] += count * ms;
                        batches[mode] = Math.Clamp((int)Math.Round(70 / ms), 1, 16384);
                    }

                    warmup++;
                }

                for (var round = 0; round < 13; round++)
                {
                    foreach (var mode in Order(modes, round))
                    {
                        Batch(children[mode], log, name, mode, "warm", round, batches[mode]);
                    }
                }

                foreach (var (mode, child) in children)
                {
                    Snapshot(folder, name, mode, "last", child);
                    child.StandardInput.Close();
                    Finish(child);
                }
            }
            finally
            {
                foreach (var child in children.Values)
                {
                    if (!child.HasExited)
                    {
                        child.StandardInput.Close();
                    }

                    child.Dispose();
                }
            }
        }
    }

    private static IEnumerable<string> Order(string[] modes, int round)
    {
        // Over a full rotation each mode occupies each position once, including for two modes.
        for (var i = 0; i < modes.Length; i++)
        {
            yield return modes[(round + i) % modes.Length];
        }
    }

    private static Process Launch(string root, string mode, string name, bool server)
    {
        var folder = mode is "nopgo" or "untiered" or "narrow" or "fulljit" or "norr" ? "jit" : mode;
        var app = OperatingSystem.IsWindows() ? "Trial.exe" : "Trial";
        var info = new ProcessStartInfo(Path.Combine(root, folder, app))
        {
            RedirectStandardOutput = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        info.ArgumentList.Add(name);
        if (server)
        {
            info.ArgumentList.Add("server");
        }

        if (mode == "nopgo")
        {
            info.Environment["DOTNET_TieredPGO"] = "0";
        }
        else if (mode == "untiered")
        {
            info.Environment["DOTNET_TieredCompilation"] = "0";
        }
        else if (mode == "narrow")
        {
            info.Environment["DOTNET_EnableAVX"] = "0";
        }
        else if (mode is "fulljit" or "norr")
        {
            info.Environment["DOTNET_ReadyToRun"] = "0";
            if (mode == "fulljit")
            {
                info.Environment["DOTNET_TieredCompilation"] = "0";
            }
        }

        return Process.Start(info) ?? throw new InvalidOperationException("Process did not start.");
    }

    private static void Finish(Process child)
    {
        child.WaitForExit();
        if (child.ExitCode != 0)
        {
            throw new InvalidOperationException($"Exit code {child.ExitCode}.");
        }
    }

    private static string Read(Process child) =>
        child.StandardOutput.ReadLine() ?? throw new InvalidOperationException("Missing output.");

    private static void Snapshot(string folder, string name, string mode, string stage, Process child)
    {
        child.StandardInput.WriteLine("check");
        File.WriteAllText(Path.Combine(folder, $"{name}-{mode}-{stage}.csv"), Read(child));
    }

    private static double Batch(Process child, StreamWriter log, string name, string mode, string stage,
        int round, int count)
    {
        child.StandardInput.WriteLine(count.ToString(CultureInfo.InvariantCulture));
        var parts = Read(child).Split(',');
        var ms = double.Parse(parts[0], CultureInfo.InvariantCulture);
        log.WriteLine(FormattableString.Invariant($"{name},{mode},{stage},{round},{count},{parts[0]},,,{parts[1]}"));
        return ms;
    }
}
