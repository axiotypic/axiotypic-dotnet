// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using Axiotypic.Bayesian.Sampling;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian.Comparison;

// Only used on a single worker, outside the end-to-end timings. Count before calling even if the target throws.
internal sealed class Counter(ILogDensity target) : ILogDensity
{
    public int CoordinateCount => target.CoordinateCount;
    internal long Calls { get; private set; }
    internal long NonfiniteCalls { get; private set; }

    public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
    {
        Calls++;
        var value = target.Evaluate(position, gradient);
        if (!double.IsFinite(value) || gradient.ContainsAnyExceptInRange(-double.MaxValue, double.MaxValue))
        {
            NonfiniteCalls++;
        }

        return value;
    }
}

// Iteration zero denotes the initial search. Each positive index starts a new dual average.
internal sealed record MetricTrace(double[] InverseMass, int[] SearchAt, long SearchCalls);

internal sealed class SearchAudit(Counter target) : IStepSearchObserver
{
    private long _before;
    internal List<int> Iterations { get; } = [];
    internal long Calls { get; private set; }

    public void Starting(int iteration)
    {
        Iterations.Add(iteration);
        _before = target.Calls;
    }

    public void Finished() => Calls += target.Calls - _before;
}

internal sealed record Work(int RejectedStarts, long WarmupCalls, long SamplingCalls,
    long WarmupSteps, long SamplingSteps, int MetricRefreshes, int Searches, long MinSearchCalls, long MaxSearchCalls,
    int WarmupDivergences, int WarmupDepthHits, double WarmupReplayMs)
{
    internal MetricTrace[] Metrics { get; private init; } = [];

    // The driver records every start, the completed warm-ups and every retained step. It does not timestamp the
    // boundary. Replay the same warm-ups separately, with the stream immediately after each chain's random starts.
    internal static Work Measure(ILogDensity target, SamplingRecord record, NutsSample sample, long totalCalls,
        CancellationToken token) => Measure(target, record, sample, totalCalls, MassAdaptationMode.Position, token);

    internal static Work Measure(ILogDensity target, SamplingRecord record, NutsSample sample, long totalCalls,
        MassAdaptationMode mode, CancellationToken token, StepTrial? trial = null,
        Action<MetricSetup>? report = null)
    {
        var options = record.Options;
        var counter = new Counter(target);
        var integrator = new LeapfrogIntegrator(counter);
        var zero = new double[counter.CoordinateCount];
        var starts = 0;
        var updates = 0;
        var restarts = 0;
        var metrics = new MetricTrace[options.Chains];
        long warmCalls = 0;
        long warmSteps = 0;
        long sampleSteps = 0;
        var retainedDivergences = 0;
        var divergences = 0;
        var hits = 0;
        var elapsed = TimeSpan.Zero;
        foreach (var chain in sample.Chains)
        {
            var history = record.Chains[chain.Index];
            var attempts = history.Attempts;
            starts += attempts.Length;
            var rng = PhiloxStreams.Create(options.Seed, RandomStreamOperation.BayesianFit, job: chain.Index);
            // Supplied starts leave the random stream untouched.
            if (record.Initialization != SamplingData.Supplied)
            {
                foreach (var attempt in attempts)
                {
                    foreach (var coordinate in attempt.Position)
                    {
                        if (coordinate != 2 * ((2 * rng.NextDouble()) - 1))
                        {
                            throw new InvalidOperationException("The initialization stream changed.");
                        }
                    }
                }
            }

            var start = integrator.CreateState(attempts[^1].Position.AsSpan(), zero);
            var audit = new SearchAudit(counter);
            var before = counter.Calls;
            List<WarmupStep>? path = trial is null ? null : new(options.Warmup);
            var clock = Stopwatch.GetTimestamp();
            var warm = NutsWarmup.RunChain(start, rng, options, mode, out var chainRestarts, token,
                trial?.Optimizer, path is null ? null : path.Add, report: report, searches: audit);
            elapsed += Stopwatch.GetElapsedTime(clock);
            warmCalls += counter.Calls - before;
            if (history.Warmup is not { } saved || warm.InitialStepSize != saved.InitialStepSize
                || warm.Trajectory.StepSize != chain.StepSize || warm.LeapfrogSteps != saved.LeapfrogSteps
                || warm.Divergences != chain.WarmupDivergences || warm.MaximumDepthHits != chain.WarmupMaximumDepthHits
                || warm.MassUpdates != chain.MassUpdates || warm.MeanAcceptance != chain.WarmupMeanAcceptance
                || !warm.Trajectory.Integrator.InverseMass.SequenceEqual(chain.InverseMass)
                || !Fit.SameMetric(warm.Trajectory.Integrator.Correction, chain.Correction))
            {
                throw new InvalidOperationException("The warm-up replay changed the tuning or step count.");
            }

            if (path is not null)
            {
                trial!.Record(chain, [.. path]);
            }

            metrics[chain.Index] = new(chain.InverseMass.ToArray(), [.. audit.Iterations], audit.Calls);
            updates += warm.MassUpdates;
            restarts += chainRestarts;
            warmSteps += warm.LeapfrogSteps;
            divergences += warm.Divergences;
            hits += warm.MaximumDepthHits;
            foreach (var draw in chain.Diagnostics)
            {
                sampleSteps += draw.LeapfrogSteps;
                retainedDivergences += draw.Termination == NutsTermination.Divergence ? 1 : 0;
            }
        }

        // A metric change reevaluates one position. A divergent step can overflow before Evaluate, at most
        // once per divergent trajectory. Bound the search share instead of counting such a step as a call.
        var searches = restarts + (options.InitialStepSize.HasValue ? 0 : options.Chains);
        var searchCalls = metrics.Sum(m => m.SearchCalls);
        var residual = warmCalls - updates - warmSteps;
        var samplingCalls = totalCalls - starts - warmCalls;
        if (samplingCalls > sampleSteps || samplingCalls < sampleSteps - retainedDivergences
            || searches != metrics.Sum(m => m.SearchAt.Length) || searchCalls < residual || searchCalls > residual + divergences)
        {
            throw new InvalidOperationException("The recorded steps cannot account for the observed calls.");
        }

        return new(starts - options.Chains, warmCalls, samplingCalls, warmSteps, sampleSteps,
            updates, searches, Math.Max(0, residual), searches == 0 ? 0 : residual + divergences,
            divergences, hits, elapsed.TotalMilliseconds)
        { Metrics = metrics };
    }
}
