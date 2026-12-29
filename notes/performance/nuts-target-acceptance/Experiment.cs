// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace NutsAcceptance;

internal static class Experiment
{
    internal const string Header =
        "model,dimensions,warmup,target,seed,order,finalWindow,wallMs,evalWarm,evalSample,warmDiv,warmDepth," +
        "div,depth,accept,step,minBfmi,maxRhat,minBulk,minTail,mean0,mean1,second0,second1,spread";

    internal const int FinalWindow = 50;
    private const int Chains = 4;
    private const int Draws = 1000;

    // Each of the six permutations occurs once per six seeds.
    internal static double Target(int seed, int order)
    {
        ReadOnlySpan<double> targets = [0.8, 0.9, 0.95];
        var index = (seed - 1 + order) % 3;
        return targets[(seed - 1) / 3 % 2 == 0 ? index : 2 - index];
    }

    internal static void Run(TextWriter writer, bool smoke)
    {
        writer.WriteLine(Header);
        string[] names = ["groups", "schools", "saturation", "sigmoid", "banana", "growth"];
        var models = names.ToDictionary(name => name, Models.Create, StringComparer.Ordinal);
        // Warm the sampling loop before timing.
        _ = Sample(models["groups"], 20261227, 0, 500, 0.8);
        foreach (var (name, seed) in Cases())
        {
            foreach (var budget in new[] { 500, 1000 })
            {
                for (var order = 0; order < 3; order++)
                {
                    writer.WriteLine(Fit(models[name], name, seed, budget, order, out _));
                }
            }

            Console.WriteLine($"Completed {name} seed {seed}.");
        }

        // Preserve the three original batches and their order in the archive.
        IEnumerable<(string Name, int Seed)> Cases()
        {
            for (var seed = 1; seed <= (smoke ? 1 : 24); seed++)
            {
                foreach (var name in names[..^1])
                {
                    yield return (name, seed);
                }
            }

            if (!smoke)
            {
                for (var seed = 25; seed <= 72; seed++)
                {
                    yield return ("groups", seed);
                }
            }

            for (var seed = 1; seed <= (smoke ? 1 : 6); seed++)
            {
                yield return ("growth", seed);
            }
        }
    }

    internal static string Fit(CompiledModel model, string name, int seed, int budget, int order,
        out double[][] firstCoordinate)
    {
        var target = Target(seed, order);
        var result = new Chain[Chains];
        var startTime = Stopwatch.GetTimestamp();
        Parallel.For(0, Chains, new ParallelOptions { MaxDegreeOfParallelism = Chains },
            i => result[i] = Sample(model, seed, i, budget, target));
        var elapsed = Stopwatch.GetElapsedTime(startTime).TotalMilliseconds;
        firstCoordinate = result.Select(c => c.Values[0]).ToArray();

        var diagnostics = Enumerable.Range(0, model.CoordinateCount)
            .Select(j => ChainDiagnostics.EvaluateRanks(result.Select(c => c.Values[j]).ToArray())).ToArray();
        double Mean(int i, Func<double, double> f) => result.Average(c => c.Values[i].Average(f));

        object[] fields =
        [
            name, model.CoordinateCount, budget, target, seed, order, FinalWindow, elapsed,
            result.Sum(c => c.Warm), result.Sum(c => c.Calls), result.Sum(c => c.WarmDiv), result.Sum(c => c.WarmHits),
            result.Sum(c => c.Div), result.Sum(c => c.Hits), result.Average(c => c.Accept),
            result.Average(c => c.Step), result.Min(c => c.Bfmi), diagnostics.Max(d => d.RankNormalizedRHat),
            diagnostics.Min(d => d.BulkEffectiveSampleSize), diagnostics.Min(d => d.TailEffectiveSampleSize),
            Mean(0, x => x), Mean(1, x => x), Mean(0, x => x * x), Mean(1, x => x * x),
            name == "groups" ? Mean(1, Math.Exp) : ""
        ];
        return string.Join(",", fields.Select(x => Convert.ToString(x, CultureInfo.InvariantCulture)));
    }

    private static Chain Sample(CompiledModel model, int seed, int chain, int budget, double target)
    {
        var rng = PhiloxStreams.Create((ulong)seed, RandomStreamOperation.BayesianFit, 0, chain);
        var counter = new Counter(model);
        var integrator = new LeapfrogIntegrator(counter);
        var position = new double[model.CoordinateCount];
        for (var j = 0; j < position.Length; j++)
        {
            position[j] = 2 * (2 * rng.NextDouble() - 1);
        }

        var initial = integrator.CreateState(position, new double[position.Length]);
        var tuning = NutsWarmup.RunAdaptive(initial, rng, budget, target);
        int warm = counter.Calls, divergences = 0, hits = 0;
        var state = tuning.State;
        var values = Enumerable.Range(0, model.CoordinateCount).Select(_ => new double[Draws]).ToArray();
        double acceptance = 0, difference = 0;
        var energy = new double[Draws];
        for (var i = 0; i < Draws; i++)
        {
            var transition = tuning.Trajectory.Transition(state, rng);
            state = transition.State;
            for (var j = 0; j < values.Length; j++)
            {
                values[j][i] = state.Position[j];
            }

            divergences += transition.Termination == NutsTermination.Divergence ? 1 : 0;
            hits += transition.Termination == NutsTermination.MaximumDepth ? 1 : 0;
            acceptance += transition.MeanAcceptance;
            energy[i] = state.Hamiltonian;
            if (i > 0)
            {
                difference += Math.Pow(energy[i] - energy[i - 1], 2);
            }
        }

        var mean = energy.Average();
        return new(values, warm, counter.Calls - warm, tuning.Divergences, tuning.MaximumDepthHits, divergences, hits,
            acceptance / Draws, tuning.Trajectory.StepSize, difference / energy.Sum(x => (x - mean) * (x - mean)));
    }

    private sealed record Chain(double[][] Values, int Warm, int Calls, int WarmDiv, int WarmHits, int Div, int Hits,
        double Accept, double Step, double Bfmi);

    private sealed class Counter(CompiledModel target) : ILogDensity
    {
        public int CoordinateCount => target.CoordinateCount;
        internal int Calls { get; private set; }

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            Calls++;
            return target.Evaluate(position, gradient);
        }
    }
}
