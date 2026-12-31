// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian.Comparison;

// Runs fits, scores the draws of either library with the same diagnostics and appends one JSON row for each fit.
internal static class Fits
{
    internal const int Chains = 4;
    internal const double TargetAcceptance = 0.9;

    // The transitions after the last change of the mass, which alone set the final step.
    internal const int FinalWindow = 50;

    internal static readonly JsonSerializerOptions Json = new()
    {
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    internal static void WriteData(Problem problem, string path)
    {
        var data = problem.Data;
        var typical = problem.Target.Parameters.ToDictionary(p => p.Name, p => problem.Typical.AsSpan(p.Offset, p.Length).ToArray());
        File.WriteAllText(path, JsonSerializer.Serialize(new
        {
            data.Group,
            data.Groups,
            data.X,
            data.Item,
            data.Items,
            data.Count,
            data.Y,
            problem.Main,
            Typical = typical,
        }, Json));
    }

    internal static void Run(string output, Problem problem, MassAdaptationMode mode, ulong seed, int warmup, int draws,
        bool again)
    {
        var options = new NutsOptions(seed)
        {
            Chains = Chains,
            Warmup = warmup,
            Draws = draws,
            TargetAcceptance = TargetAcceptance,
            MaxDegreeOfParallelism = Chains,
        };
        var paths = new ConcurrentBag<LoggedStep>();
        var start = Stopwatch.GetTimestamp();
        var run = NutsSampler.SampleRecordedCore(problem.Target, options, null, mode, CancellationToken.None,
            (initial, target) =>
            {
                var path = new LoggedStep(initial, target);
                paths.Add(path);
                return path;
            });
        var seconds = Stopwatch.GetElapsedTime(start).TotalSeconds;
        var sample = run.Sample ?? throw new InvalidOperationException("The fit failed.", run.Failure);
        var chains = sample.Chains.Select((chain, i) =>
        {
            var diagnostics = chain.Diagnostics.ToArray();
            // Each restart makes a new path. The one that ends at the frozen step belongs to this chain.
            var last = paths.Single(path => path.SmoothedStepSize == chain.StepSize && path.Updates.Count >= FinalWindow - 1);
            var window = last.Updates.ToArray();
            var steps = window.Select(update => Math.Log(update.Step)).ToArray();
            return new ChainRow(chain.StepSize, diagnostics.Average(d => d.MeanAcceptance), diagnostics.Average(d => d.LeapfrogSteps),
                window.Average(update => update.Acceptance), Deviation(steps),
                diagnostics.Count(d => d.Termination == NutsTermination.Divergence),
                diagnostics.Count(d => d.Termination == NutsTermination.MaximumDepth), Bfmi(diagnostics.Select(d => d.Energy).ToArray()));
        }).ToArray();
        var coordinates = problem.Target.CoordinateCount;
        double[][] Values(int j) => Series(draws, (chain, draw) => sample.Chains[chain].Position(draw)[j]);
        var warmupSteps = run.Record.Chains.Sum(chain => chain.Warmup!.LeapfrogSteps);
        if (mode == MassAdaptationMode.LowRankFisher)
        {
            // The library drops the correction when its last window has more than 200 draws.
            chains = [.. chains.Zip(sample.Chains, (row, chain) => row with { Rank = chain.Correction?.Rank ?? 0 })];
        }

        var row = Row("Axiotypic", problem, mode.ToString(), seed, warmup, draws, seconds, warmupSteps, chains,
            coordinates, Values);
        Append(output, row);
        var curves = StepCurve.Measure(problem, sample, seed);
        foreach (var curve in curves)
        {
            Append(output, curve with { Mode = mode.ToString() });
        }

        if (!again)
        {
            return;
        }

        start = Stopwatch.GetTimestamp();
        var (values, atTarget) = StepCurve.SampleAtTarget(problem, sample, curves, seed);
        Append(output, Row("Axiotypic", problem, $"{mode}, step at target", seed, 0, draws,
            Stopwatch.GetElapsedTime(start).TotalSeconds, 0, atTarget, coordinates,
            j => Series(draws, (chain, draw) => values[chain][(draw * coordinates) + j])));
    }

    // Reads what fit.py wrote: a JSON file and the draws of every coordinate on the scale that the sampler uses.
    internal static void Score(string output, string folder, string file)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, file)));
        var root = document.RootElement;
        var draws = root.GetProperty("draws").GetInt32();
        var problem = Problem.Create(root.GetProperty("model").GetString()!, root.GetProperty("size").GetInt32(),
            root.GetProperty("form").GetString()!);
        var mass = root.GetProperty("mass").GetString();
        var coordinates = problem.Target.CoordinateCount;
        var bytes = File.ReadAllBytes(Path.Combine(folder, Path.ChangeExtension(file, ".f8")));
        var values = new double[bytes.Length / sizeof(double)];
        Buffer.BlockCopy(bytes, 0, values, 0, bytes.Length);
        var order = root.GetProperty("coordinates").EnumerateArray().Select(entry => (Name: entry[0].GetString()!, Length: entry[1].GetInt32())).ToArray();
        // Python lists the parameters in its own order.
        var source = new int[coordinates];
        var next = 0;
        foreach (var (name, length) in order)
        {
            for (var i = 0; i < length; i++)
            {
                source[problem.Coordinate(name) + i] = next++;
            }
        }

        if (next != coordinates || values.Length != Chains * draws * coordinates)
        {
            throw new InvalidOperationException($"{file} does not hold every coordinate.");
        }

        var chains = root.GetProperty("chains").EnumerateArray().Select(chain => new ChainRow(
            chain.GetProperty("step").GetDouble(), chain.GetProperty("acceptance").GetDouble(), chain.GetProperty("steps").GetDouble(),
            null, null, chain.GetProperty("divergences").GetInt32(), chain.GetProperty("depthHits").GetInt32(),
            Bfmi([.. chain.GetProperty("energy").EnumerateArray().Select(e => e.GetDouble())]))).ToArray();
        double[][] Values(int j) => Series(draws, (chain, draw) => values[(((chain * draws) + draw) * coordinates) + source[j]]);
        Append(output, Row(root.GetProperty("engine").GetString()!, problem, mass == "diag" ? "nutpie" : $"nutpie, {mass}", root.GetProperty("seed").GetUInt64(),
            root.GetProperty("warmup").GetInt32(), draws, root.GetProperty("seconds").GetDouble(),
            root.GetProperty("warmupSteps").GetInt64(), chains, coordinates, Values));
    }

    internal static FitRow Row(string engine, Problem problem, string mode, ulong seed, int warmup, int draws, double seconds,
        long warmupSteps, ChainRow[] chains, int coordinates, Func<int, double[][]> values)
    {
        var ranks = new RankDiagnostics[coordinates];
        Parallel.For(0, coordinates, j => ranks[j] = ChainDiagnostics.EvaluateRanks(values(j)));
        double[][][]? every = null;
        if (problem.Shared.Any(entry => problem.Shifts(entry.Name)))
        {
            // Only shared coordinates enter the conversion. Check it on the last draw.
            double[] last = [.. Enumerable.Range(0, coordinates).Select(j => values(j)[^1][^1])];
            problem.CheckOriginal(j => last[j]);
            every = new double[coordinates][][];
            foreach (var (_, j) in problem.Shared)
            {
                every[j] = values(j);
            }
        }

        var main = new Dictionary<string, MainRow>();
        Dictionary<string, double>? sampled = null;
        foreach (var (name, coordinate) in problem.Shared)
        {
            var series = values(coordinate);
            var rank = ranks[coordinate];
            if (problem.Shifts(name))
            {
                (sampled ??= [])[name] = Deviation([.. series.SelectMany(chain => chain)]);
                series = Series(draws, (chain, draw) => problem.Original(name, coordinate, j => every![j][chain][draw]));
                rank = ChainDiagnostics.EvaluateRanks(series);
            }

            double[] all = [.. series.SelectMany(chain => chain)];
            main[name] = new(rank.RankNormalizedRHat, rank.BulkEffectiveSampleSize, rank.TailEffectiveSampleSize,
                all.Average(), Deviation(all));
        }

        // The limits of CheckSampling, applied to every shared quantity. The row also holds the extremes over all coordinates.
        var failures = new List<string>();
        Check(chains.Sum(chain => chain.Divergences) > 0, "divergences");
        Check(chains.Sum(chain => chain.DepthHits) > 0, "depth");
        Check(!(chains.Min(chain => chain.Bfmi) >= 0.3), "E-BFMI");
        Check(!(main.Values.Max(m => m.RHat) <= 1.01), "R-hat");
        Check(!(main.Values.Min(m => m.Bulk) >= 400), "bulk ESS");
        Check(!(main.Values.Min(m => m.Tail) >= 400), "tail ESS");
        var steps = (long)Math.Round(chains.Sum(chain => chain.StepsPerDraw) * draws);
        Console.WriteLine($"{engine} {problem.Name} {coordinates} {problem.Form} {mode} seed {seed}: {seconds:F1} s, "
            + $"{(double)steps / draws / Chains:F0} steps, acceptance {chains.Average(c => c.Acceptance):F3}, "
            + $"R-hat {main.Values.Max(m => m.RHat):F3}, ESS {main.Values.Min(m => m.Bulk):F0}/{main.Values.Min(m => m.Tail):F0}, "
            + (failures.Count == 0 ? "passed" : "failed: " + string.Join(", ", failures)));
        return new("fit", engine, problem.Name, problem.Form, coordinates, mode, seed, warmup, draws, seconds, warmupSteps, steps,
            failures, main, ranks.Max(r => r.RankNormalizedRHat), ranks.Min(r => r.BulkEffectiveSampleSize),
            ranks.Min(r => r.TailEffectiveSampleSize), chains, sampled);

        void Check(bool fails, string name)
        {
            if (fails)
            {
                failures.Add(name);
            }
        }
    }

    internal static double[][] Series(int draws, Func<int, int, double> value) =>
        [.. Enumerable.Range(0, Chains).Select(chain => Enumerable.Range(0, draws).Select(draw => value(chain, draw)).ToArray())];

    internal static double Deviation(double[] values)
    {
        var mean = values.Average();
        return Math.Sqrt(values.Sum(x => (x - mean) * (x - mean)) / (values.Length - 1));
    }

    internal static double Bfmi(double[] energy)
    {
        var mean = energy.Average();
        var differences = energy.Zip(energy.Skip(1), (a, b) => (b - a) * (b - a)).Sum();
        return differences / energy.Sum(e => (e - mean) * (e - mean));
    }

    internal static void Append(string output, object row) => File.AppendAllText(output, JsonSerializer.Serialize(row, row.GetType(), Json) + "\n");

    // Passes every update on to the library's own rule, so that the fit is the one that a user gets.
    private sealed class LoggedStep(double initial, double target) : IStepAdaptation
    {
        private readonly DualAveraging _rule = new(initial, target);
        internal List<(double Step, double Acceptance)> Updates { get; } = [];
        public double StepSize => _rule.StepSize;
        public double SmoothedStepSize => _rule.SmoothedStepSize;

        public void Update(double acceptance)
        {
            Updates.Add((_rule.StepSize, acceptance));
            _rule.Update(acceptance);
        }
    }
}

internal sealed record MainRow(double RHat, double Bulk, double Tail, double Mean, double Deviation);

// The window columns describe the last updates of the warm-up: their mean acceptance and the spread of the log step. Rank counts
// the directions of the low-rank correction that the draws used.
internal sealed record ChainRow(double Step, double Acceptance, double StepsPerDraw, double? WindowAcceptance,
    double? WindowStepDeviation, int Divergences, int DepthHits, double Bfmi, int? Rank = null);

// Main holds the shared quantities as the standard form defines them. Sampled holds the standard deviations of the coordinates
// that another form samples in place of a and b.
internal sealed record FitRow(string Kind, string Engine, string Model, string Form, int Coordinates, string Mode, ulong Seed,
    int Warmup, int Draws, double Seconds, long WarmupSteps, long Steps, List<string> Failures, Dictionary<string, MainRow> Main,
    double LargestRHat, double SmallestBulk, double SmallestTail, ChainRow[] Chains, Dictionary<string, double>? Sampled = null);
