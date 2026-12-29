// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.CalibrationFixture;

namespace Axiotypic.Statistics.Bayesian.Comparison;

internal static class Study
{
    internal enum Arm { Main, Step80, Target95 }

    // Warm-up uses the instantaneous step. Only the frozen step changes.
    private sealed class ShorterStep(double initial, double target) : IStepAdaptation
    {
        private readonly DualAveraging _inner = new(initial, target);
        public double StepSize => _inner.StepSize;
        public double SmoothedStepSize => 0.8 * _inner.SmoothedStepSize;
        public void Update(double acceptance) => _inner.Update(acceptance);
    }

    internal static NutsOptions OptionsFor(NutsOptions options, Arm arm) =>
        arm == Arm.Target95 ? options with { TargetAcceptance = 0.95 } : options;

    internal static StepFactory? Optimizer(Arm arm) =>
        arm == Arm.Step80 ? (initial, acceptance) => new ShorterStep(initial, acceptance) : null;

    internal static NutsSample Sample(ILogDensity target, NutsOptions options, Arm arm)
    {
        var run = NutsSampler.SampleRecordedCore(target, OptionsFor(options, arm), null,
            MassAdaptationMode.Position, default, Optimizer(arm));
        return run.Sample ?? throw run.Failure!;
    }

    // An omitted group scale Jacobian makes the posterior improper. The test expects an invalid
    // scale before the batch completes, so there is no rank histogram for this case.
    internal static void CheckImproper(string parameter)
    {
        foreach (var arm in Enum.GetValues<Arm>())
        {
            for (var i = 0; i < Short.Datasets; i++)
            {
                var problem = Generate(Family.Gaussian, Short, Seed, i, new(OmittedJacobian: parameter));
                try
                {
                    var sample = Sample(problem.Target, problem.Options, arm);
                    problem.Ranks(Posterior.From(sample, problem.Model, default));
                }
                catch (ArithmeticException e) when (
                    e.Message.Contains($"Invalid '{parameter}'", StringComparison.Ordinal))
                {
                    Console.WriteLine($"{arm} invalid {parameter} at dataset {i}");
                    break;
                }

                if (i == Short.Datasets - 1)
                {
                    throw new InvalidOperationException($"{arm} missed the omitted Jacobian for {parameter}.");
                }
            }
        }
    }

    internal static bool Compare(Family family, Settings settings, uint seed, Fault? fault = null,
        Predicate<Result>? expected = null)
    {
        var arms = Enum.GetValues<Arm>();
        var results = arms.Select(_ => new Fit[settings.Datasets]).ToArray();
        var clock = Stopwatch.StartNew();
        Parallel.For(0, settings.Datasets, index =>
        {
            var problem = Generate(family, settings, seed, index, fault ?? new());
            // Rotate execution order to spread JIT and scheduling effects across the arms.
            for (var i = 0; i < arms.Length; i++)
            {
                var slot = (index + i) % arms.Length;
                results[slot][index] = Measure(problem, arms[slot], index);
            }
        });
        Console.WriteLine($"{family} {seed} {settings} {fault} elapsed {clock.Elapsed}");
        var passed = true;
        for (var i = 0; i < arms.Length; i++)
        {
            var fits = results[i];
            var divergences = fits.Sum(f => f.Events.Length);
            var worst = fits.MaxBy(f => f.Events.Length)!;
            var calls = fits.Sum(f => f.Calls);
            var ranks = Summarize(family, settings, seed, fits.Select(f => f.Ranks).ToArray(), divergences);
            var affected = fits.Count(f => f.Events.Length > 0);
            var undefined = fits.Count(f => !double.IsFinite(f.Bulk + f.Tail));
            var rejected = string.Join(", ", ranks.Quantities.Where(ranks.Rejects));
            Console.WriteLine($"{arms[i]} divergences {divergences} affected {affected} " +
                $"worst {worst.Index}/{worst.Events.Length} depth {fits.Sum(f => f.DepthHits)} " +
                $"acceptance {fits.Average(f => f.Acceptance):F5}");
            Console.WriteLine($"warm {fits.Sum(f => f.WarmDivergences)} depth {fits.Sum(f => f.WarmDepth)} " +
                $"step {fits.Average(f => f.Step):G5} calls {calls} seconds {fits.Sum(f => f.Seconds):F3}");
            Console.WriteLine($"ESS/1000 bulk {1000 * fits.Sum(f => f.Bulk) / calls:F4} " +
                $"tail {1000 * fits.Sum(f => f.Tail) / calls:F4} undefined {undefined}");
            Console.WriteLine($"min p {ranks.MinimumPValue:G5} rejected {rejected}");
            Console.WriteLine(ranks.Report);
            if (!(expected?.Invoke(ranks) ?? ranks.Passes))
            {
                Console.Error.WriteLine($"Unexpected ranks for {family} {seed} {settings} {fault} {arms[i]}.");
                passed = false;
            }

            foreach (var fit in fits.Where(f => f.Events.Length > 0))
            {
                Console.WriteLine($"events {arms[i]} {fit.Index} {fit.Step:G6} " +
                    $"{fit.Acceptance:F5} {string.Join(' ', fit.Events)}");
            }
        }

        return passed;
    }

    private sealed record Fit(int Index, int[] Ranks, double Step, int WarmDivergences, int WarmDepth,
        int[] Events, int DepthHits, double Acceptance, long Calls, double Seconds, double Bulk, double Tail);

    private static Fit Measure(Problem problem, Arm arm, int index)
    {
        var counter = new Counter(problem.Target);
        var start = Stopwatch.GetTimestamp();
        var sample = Sample(counter, problem.Options, arm);
        var seconds = Stopwatch.GetElapsedTime(start).TotalSeconds;
        var chain = sample.Chains[0];
        var diagnostics = chain.Diagnostics;
        List<int> events = [];
        var hits = 0;
        var acceptance = 0d;
        for (var i = 0; i < diagnostics.Length; i++)
        {
            if (diagnostics[i].Termination == NutsTermination.Divergence)
            {
                events.Add(i);
            }

            hits += diagnostics[i].Termination == NutsTermination.MaximumDepth ? 1 : 0;
            acceptance += diagnostics[i].MeanAcceptance;
        }

        var ranks = problem.Ranks(Posterior.From(sample, problem.Model, default));
        var intercept = Efficiency("beta");
        var scale = Efficiency("group.intercept.scale");
        return new(index, ranks, chain.StepSize, chain.WarmupDivergences, chain.WarmupMaximumDepthHits,
            [.. events], hits, acceptance / diagnostics.Length, counter.Calls, seconds,
            Math.Min(intercept.BulkEffectiveSampleSize, scale.BulkEffectiveSampleSize),
            Math.Min(intercept.TailEffectiveSampleSize, scale.TailEffectiveSampleSize));

        RankDiagnostics Efficiency(string name)
        {
            var offset = problem.Model.Parameters.Single(p => p.Name == name).Offset;
            var values = new double[problem.Options.Draws];
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = chain.Position(i)[offset];
            }

            return ChainDiagnostics.EvaluateRanks(new[] { values });
        }
    }
}
