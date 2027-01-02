// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Axiotypic.Benchmarking;

namespace Axiotypic.Statistics.Bayesian.PyMCComparison;

/// <summary>One build of the shared CmdStan entry point. Each model gets a fresh translation and object file.</summary>
internal sealed class StanBuild(string directory, string cmdstan) : IDisposable
{
    private readonly DirectoryInfo _work = Directory.CreateDirectory(Path.Combine(cmdstan, $"compare-{Guid.NewGuid():N}"));

    internal double DriverSeconds { get; private set; }

    internal static string Compiler(string cmdstan)
    {
        // ResultFile compares this string on resume. Print the fields in order even with parallel MAKEFLAGS.
        var options = Machine.Output("make", "--no-print-directory", "-s", "-j1", "-C", cmdstan, "print-CXX",
            "print-CXX_MAJOR", "print-CXX_MINOR", "print-CXXFLAGS", "print-CXXFLAGS_PROGRAM", "print-CPPFLAGS",
            "print-STANCFLAGS") ?? throw new InvalidOperationException("Could not read the CmdStan compiler options.");
        return string.Join("; ", options.Split('\n').Select(line => string.Join(' ', line.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim()));
    }

    internal StanEngine Build(string model, JsonElement data)
    {
        var source = Path.Combine(directory, "stan");
        var main = Path.Combine(_work.FullName, "gradient.cpp");
        var entryPoint = $"CMDSTAN_MAIN={_work.Name}/gradient.cpp";
        if (!File.Exists(main))
        {
            File.Copy(Path.Combine(source, "gradient.cpp"), main);
            // CmdStan appends a suffix for options such as STAN_THREADS. Time the object its link rule uses.
            var driver = Machine.Output("make", "--no-print-directory", "-s", "-C", cmdstan, entryPoint, "print-CMDSTAN_MAIN_O");
            if (driver?.Split('=', 2, StringSplitOptions.TrimEntries) is not ["CMDSTAN_MAIN_O", var target]
                || !target.StartsWith(_work.Name + "/", StringComparison.Ordinal) || !target.EndsWith(".o", StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Could not determine the CmdStan entry point object from '{driver}'.");
            }

            var started = Stopwatch.GetTimestamp();
            Make(target);
            DriverSeconds = Stopwatch.GetElapsedTime(started).TotalSeconds;
        }

        // Time only the C++ object build. Translation, linking and the common main are separate Make targets.
        File.Copy(Path.Combine(source, model + ".stan"), Path.Combine(_work.FullName, model + ".stan"));
        var stem = $"{_work.Name}/{model}";
        Make(stem + ".hpp");
        var clock = Stopwatch.GetTimestamp();
        Make(stem + ".o");
        var compile = Stopwatch.GetElapsedTime(clock).TotalSeconds;
        var program = OperatingSystem.IsWindows() ? model + ".exe" : model;
        Make($"{_work.Name}/{program}");
        return new(_work.FullName, program, model, data, compile);

        void Make(string target) => StanCheck.Execute(cmdstan, "make", entryPoint, target);
    }

    public void Dispose() => _work.Delete(recursive: true);
}

/// <summary>A CmdStan executable for one model. All four chains use the same seed and distinct chain ids.</summary>
internal sealed class StanEngine(string folder, string program, string model, JsonElement data, double compileSeconds)
    : IEngine, IDisposable
{
    private const int Chains = 4;
    private readonly AxiotypicEngine _reference = new(model, data);
    private WorkerProcess? _timer;

    public string Name => "stan";
    public double CompileSeconds => compileSeconds;

    internal bool Check() => StanCheck.Check(folder, program, model, data, _reference);

    public double GradientSeconds(IReadOnlyList<Dictionary<string, double[]>> points, double seconds)
    {
        if (_timer is null)
        {
            var positions = points.Select(point => _reference.Parameters.SelectMany(p => point[p.Name]).ToArray());
            File.WriteAllText(Path.Combine(folder, "gradients.json"), JsonSerializer.Serialize(new { params_r = positions }));
            _timer = new(Name, Start("time_gradients"));
        }

        return TurnTimer.SecondsPerCall(rounds => _timer.Send(rounds).GetDouble(), seconds) / points.Count;
    }

    public void Dispose() => _timer?.Dispose();

    public Run Fit(int seed, Settings settings)
    {
        var paths = Enumerable.Range(1, Chains).Select(i => $"chain-{i}.csv").ToArray();
        foreach (var path in paths)
        {
            File.Delete(Path.Combine(folder, path));
        }

        var clock = Stopwatch.GetTimestamp();
        Task.WhenAll(paths.Select((path, i) => Sample(path, i + 1))).GetAwaiter().GetResult();
        var sampling = Stopwatch.GetElapsedTime(clock).TotalSeconds;

        clock = Stopwatch.GetTimestamp();
        var names = _reference.Parameters.SelectMany(StanCheck.Columns).ToArray();
        var values = new double[Chains * settings.Draws * names.Length];
        var counts = new Counts[Chains];
        Parallel.For(0, Chains, i =>
        {
            counts[i] = Read(Path.Combine(folder, paths[i]), settings, names, values, i);
        });
        var conversion = Stopwatch.GetElapsedTime(clock).TotalSeconds;
        return new(new(values, Chains, settings.Draws, names.Length), sampling, conversion,
            counts.Sum(c => c.Steps), counts.Sum(c => c.WarmupSteps), counts.Sum(c => c.Divergences), counts.Sum(c => c.DepthHits));

        async Task Sample(string file, int id)
        {
            // With the pinned defaults, let CmdStan choose its own adaptation target.
            string[] adapt = settings.Target == 0.8 ? [] : ["adapt", FormattableString.Invariant($"delta={settings.Target}")];
            var info = Start(["sample", $"num_warmup={settings.Warmup}", $"num_samples={settings.Draws}", "save_warmup=1",
                .. adapt, $"id={id}", "random", $"seed={seed}", "data", "file=data.json", "output", $"file={file}",
                "sig_figs=18", "refresh=0"]);
            info.RedirectStandardOutput = true;
            using var process = Process.Start(info)!;
            var output = await process.StandardOutput.ReadToEndAsync().ConfigureAwait(false);
            await process.WaitForExitAsync().ConfigureAwait(false);
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException($"CmdStan failed for {model}, chain {id}, seed {seed}.\n{output}");
            }
        }
    }

    private ProcessStartInfo Start(params string[] arguments) =>
        new(Path.Combine(folder, program), arguments) { WorkingDirectory = folder };

    private readonly record struct Counts(long Steps, long WarmupSteps, int Divergences, int DepthHits);

    // CmdStan writes the warmup first. Its steps cost time but its draws and diagnostics do not enter the posterior.
    private static Counts Read(string path, Settings settings, string[] names, double[] values, int chain)
    {
        const string Prefix = "lp__,accept_stat__,stepsize__,treedepth__,n_leapfrog__,divergent__,energy__,";
        using var rows = File.ReadLines(path).Where(line => !line.StartsWith('#', StringComparison.Ordinal)).GetEnumerator();
        if (!rows.MoveNext() || rows.Current != Prefix + string.Join(',', names))
        {
            throw new InvalidDataException($"Unexpected CmdStan columns in {path}.");
        }

        long steps = 0, warmup = 0;
        int divergences = 0, hits = 0;
        var index = chain * settings.Draws * names.Length;
        // One extra slot detects a row that is too wide.
        var fields = new Range[names.Length + 8];
        for (var i = 0; i < settings.Warmup + settings.Draws; i++)
        {
            if (!rows.MoveNext())
            {
                throw new InvalidDataException($"Missing CmdStan draw {i + 1} in {path}.");
            }

            var line = rows.Current.AsSpan();
            if (line.Split(fields, ',') != names.Length + 7)
            {
                throw new InvalidDataException($"Wrong number of fields at draw {i + 1} in {path}.");
            }

            var count = int.Parse(line[fields[4]], CultureInfo.InvariantCulture);
            if (i < settings.Warmup)
            {
                warmup += count;
                continue;
            }

            steps += count;
            if (int.Parse(line[fields[3]], CultureInfo.InvariantCulture) >= 10)
            {
                hits++;
            }

            divergences += int.Parse(line[fields[5]], CultureInfo.InvariantCulture);
            for (var j = 0; j < names.Length; j++)
            {
                if (!StanCsv.TryReadFinite(line[fields[7 + j]], out var value))
                {
                    throw new InvalidDataException($"Invalid or nonfinite {names[j]} at draw {i + 1} in {path}.");
                }

                values[index++] = value;
            }
        }

        if (rows.MoveNext())
        {
            throw new InvalidDataException($"More CmdStan draws than expected in {path}.");
        }

        return new(steps, warmup, divergences, hits);
    }
}
