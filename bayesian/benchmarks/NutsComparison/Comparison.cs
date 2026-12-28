// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian.Comparison;

internal sealed record Efficiency(double BulkPerSecond, double TailPerSecond, double BulkPerGradient,
    double TailPerGradient);

internal sealed record Assessment(Work Work, int Divergences, int DepthHits, double[] Ebfmi, Score[] Scores,
    double MedianMilliseconds, Efficiency Rates)
{
    internal List<string> Failures()
    {
        var failures = Scores.SelectMany(s => s.Failures()).ToList();
        if (Divergences > 0)
        {
            failures.Add("Divergences");
        }

        if (DepthHits > 0)
        {
            failures.Add("Depth limit");
        }

        if (Ebfmi.Any(e => !double.IsFinite(e) || e < 0.3))
        {
            failures.Add("E-BFMI");
        }

        return failures;
    }
}

internal sealed record Fit(string Model, NutsOptions Settings, string Initialization, double[] Milliseconds,
    long CountedCalls, long NonfiniteCalls, int StartAttempts, string[] Failures, Assessment? Results)
{
    public bool Passed => Results is not null && Failures.Length == 0;

    internal static NutsOptions Options(ulong seed) => new(seed)
    {
        Chains = 4,
        Warmup = 500,
        Draws = 1000,
        MaxDegreeOfParallelism = 1,
        AdaptMass = true,
        TargetAcceptance = 0.8,
        MaxDepth = 10,
        MaxEnergyIncrease = 1000,
    };

    internal static Fit Measure(Target target, NutsOptions options, CancellationToken token) =>
        Measure(target, options, MassAdaptationMode.Position, token);

    internal static Fit Measure(Target target, NutsOptions options, MassAdaptationMode mode, CancellationToken token,
        StepTrial? trial = null) => Measure(target, options, mode, out _, token, trial);

    internal static Fit Measure(Target target, NutsOptions options, MassAdaptationMode mode, out NutsSample? measured,
        CancellationToken token, StepTrial? trial = null, double[][]? initialPositions = null,
        Action<MetricSetup>? report = null)
    {
        measured = null;
        // The wrapper changes the runtime type of the model. Use one worker so nested row parallelism cannot differ.
        ArgumentOutOfRangeException.ThrowIfNotEqual(options.MaxDegreeOfParallelism, 1);
        var counter = new Counter(target.Model);
        var audit = NutsSampler.SampleRecordedCore(counter, options, initialPositions, mode, token,
            trial?.Optimizer);
        var record = audit.Record;
        var starts = record.Chains.Sum(c => c.Attempts.Length);
        var times = new List<double>(3);

        Fit Failed(string reason) => new(target.Name, options, record.Initialization, [.. times], counter.Calls,
            counter.NonfiniteCalls, starts, [reason], null);

        NutsSample sample;
        do
        {
            var clock = Stopwatch.GetTimestamp();
            var run = NutsSampler.SampleRecordedCore(target.Model, options, initialPositions, mode, token,
                trial?.Optimizer);
            times.Add(Stopwatch.GetElapsedTime(clock).TotalMilliseconds);
            if (!run.Succeeded)
            {
                return Failed($"Sampler failed: {run.Failure.GetBaseException().Message}");
            }

            if (!audit.Succeeded)
            {
                return Failed($"Counted run failed: {audit.Failure.GetBaseException().Message}");
            }

            if (!SameChains(audit.Sample, run.Sample))
            {
                return Failed("Counted and timed draws or diagnostics differ.");
            }

            sample = run.Sample;
        } while (times.Count < 3);

        try
        {
            var work = Work.Measure(target.Model, record, sample, counter.Calls, mode, token, trial, report);
            var result = Assess(target, sample.ToPosterior(token), work, times.Order().ElementAt(1), counter.Calls);
            measured = sample;
            return new(target.Name, options, record.Initialization, [.. times], counter.Calls, counter.NonfiniteCalls,
                starts, [.. result.Failures()], result);
        }
        catch (InvalidOperationException error)
        {
            return Failed($"Replay or scoring failed: {error.Message}");
        }
    }

    private static Assessment Assess(Target target, Posterior posterior, Work work, double milliseconds, long calls)
    {
        var scores = Array.ConvertAll(target.Quantities, q => Score.Measure(q, posterior[q.Name].ByChain()));
        var energy = Enumerable.Range(0, posterior.Options.Chains).Select(posterior.Ebfmi).ToArray();
        var seconds = milliseconds / 1000;
        var bulk = scores.Min(s => s.Ranks.BulkEffectiveSampleSize);
        var tail = scores.Min(s => s.Ranks.TailEffectiveSampleSize);
        var rates = new Efficiency(bulk / seconds, tail / seconds, bulk / calls, tail / calls);
        return new(work, posterior.Divergences, posterior.MaximumDepthHits, energy, scores, milliseconds, rates);
    }

    internal static bool SameMetric(LowRankMetric? left, LowRankMetric? right) =>
        left is null ? right is null : left.SameAs(right);

    internal static bool SameChains(NutsSample first, NutsSample second)
    {
        if (first.CoordinateCount != second.CoordinateCount || first.Chains.Count != second.Chains.Count)
        {
            return false;
        }

        foreach (var left in first.Chains)
        {
            var right = second.Chains[left.Index];
            if (!left.Diagnostics.SequenceEqual(right.Diagnostics) || left.StepSize != right.StepSize
                || !SameMetric(left.Correction, right.Correction)
                || !left.InverseMass.SequenceEqual(right.InverseMass) || left.MassUpdates != right.MassUpdates
                || left.WarmupDivergences != right.WarmupDivergences
                || left.WarmupMaximumDepthHits != right.WarmupMaximumDepthHits
                || left.WarmupMeanAcceptance != right.WarmupMeanAcceptance)
            {
                return false;
            }

            var a = left.Positions;
            var b = right.Positions;
            for (var i = 0; i < left.Diagnostics.Length; i++)
            {
                for (var j = 0; j < first.CoordinateCount; j++)
                {
                    if (a[i, j] != b[i, j])
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    }
}
