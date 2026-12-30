// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian.Comparison;

// Calls totals gradient evaluations across chains, measured for NUTS and nominal for LAPS. CallsPerChain is the average.
// WarmupCallsPerChain estimates NUTS starts, step searches and warm-up. The two errors average the squared error of the
// mean and of the mean square over the quantities, in units of the variance. Below3 and Below6 are the fractions of
// draws with ω below −3 and −6 in a funnel. Warned means a retained divergence in NUTS. In LAPS it means that the run
// reached the limit on unadjusted steps or never reached the target acceptance.
internal sealed record LapsFit(string Model, string Method, ulong Seed, double Calls, double CallsPerChain,
    double? WarmupCallsPerChain, double Milliseconds, double MeanError, double SquareError, double? Below3,
    double? Below6, bool Warned);

// Draws is the number of independent draws that would give the same average SquareError. DrawsForMeans does the same
// for MeanError.
internal sealed record LapsMethodSummary(double Calls, double CallsPerChain, double Milliseconds, double Draws,
    double DrawsForMeans, double? Below3, double? Below6, int Warned);

// TimeRatio divides the median LAPS time by the median NUTS time. InformationRatio divides Draws per call in NUTS by
// the same in LAPS. BreakEvenCores divides all LAPS calls by the warm-up calls of one NUTS chain.
internal sealed record LapsSummary(string Model, int Seeds, LapsMethodSummary Nuts, LapsMethodSummary Laps,
    double TimeRatio, double InformationRatio, double WarmupCallsPerChain, double BreakEvenCores);

internal sealed record LapsSwitch(string Model, int Chains, LapsRules Rules, ulong Seed, int UnadjustedSteps,
    bool Switched, bool Froze, int CallsPerChain, double LargestSquareError, double SquareError,
    int? CallsToSmallError);

internal static class LapsTrial
{
    internal const int Chains = 512;

    // The largest error in a second moment that the paper accepts, in units of the variance.
    private const double SmallError = 0.01;

    internal static LapsProblem[] Problems(string fixture, CancellationToken cancellationToken) =>
    [
        LapsProblem.Independent(2, 0.25, 4), LapsProblem.Rotated(), LapsProblem.Independent(50, 0.1, 10),
        LapsProblem.Funnel(centered: false), LapsProblem.Funnel(centered: true),
        LapsProblem.Radon(fixture).WithLongReference(991, cancellationToken),
        LapsProblem.Logistic().WithLongReference(992, cancellationToken),
    ];

    internal static LapsFit MeasureNuts(LapsProblem problem, NutsOptions options, CancellationToken cancellationToken)
    {
        // Count in a separate run, because the shared counter would slow the timed one. The draws are the same.
        var counter = new SharedCounter(problem.Density);
        _ = NutsSampler.Sample(counter, options, cancellationToken: cancellationToken);
        var clock = Stopwatch.GetTimestamp();
        var sample = NutsSampler.Sample(problem.Density, options, cancellationToken: cancellationToken);
        var elapsed = Stopwatch.GetElapsedTime(clock);
        var retained = 0L;
        var diverged = false;
        foreach (var chain in sample.Chains)
        {
            foreach (ref readonly var draw in chain.Diagnostics)
            {
                retained += draw.LeapfrogSteps;
                diverged |= draw.Termination == NutsTermination.Divergence;
            }
        }

        return Score(problem, "NUTS", options.Seed, Flatten(sample), elapsed, counter.Calls,
            (double)counter.Calls / options.Chains, (double)(counter.Calls - retained) / options.Chains, diverged);
    }

    internal static LapsFit MeasureLaps(LapsProblem problem, LapsOptions options, CancellationToken cancellationToken)
    {
        var clock = Stopwatch.GetTimestamp();
        var result = new LapsSampler(problem.Density, options).Run(cancellationToken: cancellationToken);
        var elapsed = Stopwatch.GetElapsedTime(clock);
        return Score(problem, "LAPS", options.Seed, result.Positions, elapsed,
            (double)result.CallsPerChain * options.Chains, result.CallsPerChain, null,
            !(result.Switched && result.Froze));
    }

    internal static LapsSwitch MeasureSwitch(LapsProblem problem, LapsOptions options,
        CancellationToken cancellationToken)
    {
        int? first = null;
        var result = new LapsSampler(problem.Density, options).Run(observe: (calls, positions) =>
            first ??= problem.Errors(positions).Squares.Max() < SmallError ? calls : null,
            cancellationToken: cancellationToken);
        var errors = problem.Errors(result.Positions).Squares;
        return new(problem.Name, options.Chains, options.Rules, options.Seed, result.UnadjustedSteps, result.Switched,
            result.Froze, result.CallsPerChain, errors.Max(), errors.Average(), first);
    }

    internal static LapsSummary Summarize(IReadOnlyCollection<LapsFit> fits)
    {
        LapsFit[] nuts = [.. fits.Where(fit => fit.Method == "NUTS")];
        LapsFit[] laps = [.. fits.Where(fit => fit.Method == "LAPS")];
        var (first, second) = (Summarize(nuts), Summarize(laps));
        var warmup = nuts.Average(fit => fit.WarmupCallsPerChain!.Value);
        return new(nuts[0].Model, nuts.Length, first, second, second.Milliseconds / first.Milliseconds,
            first.Draws / first.Calls / (second.Draws / second.Calls), warmup, second.Calls / warmup);
    }

    internal static double[] Flatten(NutsSample sample)
    {
        var length = sample.Options.Draws * sample.CoordinateCount;
        var values = new double[sample.Chains.Count * length];
        foreach (var chain in sample.Chains)
        {
            chain.Positions.FlattenTo(values.AsSpan(chain.Index * length));
        }

        return values;
    }

    private static LapsMethodSummary Summarize(LapsFit[] fits)
    {
        var times = fits.Select(fit => fit.Milliseconds).Order().ToArray();
        return new(fits.Average(fit => fit.Calls), fits.Average(fit => fit.CallsPerChain),
            (times[(times.Length - 1) / 2] + times[times.Length / 2]) / 2, 1 / fits.Average(fit => fit.SquareError),
            1 / fits.Average(fit => fit.MeanError), fits.Average(fit => fit.Below3), fits.Average(fit => fit.Below6),
            fits.Count(fit => fit.Warned));
    }

    private static LapsFit Score(LapsProblem problem, string method, ulong seed, double[] positions, TimeSpan elapsed,
        double calls, double callsPerChain, double? warmupCallsPerChain, bool warned)
    {
        var (means, squares) = problem.Errors(positions);
        return new(problem.Name, method, seed, calls, callsPerChain, warmupCallsPerChain, elapsed.TotalMilliseconds,
            means.Average(), squares.Average(), Tail(-3), Tail(-6), warned);

        double? Tail(double limit)
        {
            if (!problem.IsFunnel)
            {
                return null;
            }

            var coordinates = problem.Density.CoordinateCount;
            var count = positions.Length / coordinates;
            return (double)Enumerable.Range(0, count).Count(draw => positions[draw * coordinates] < limit) / count;
        }
    }

    // Several chains call the target at once.
    private sealed class SharedCounter(ILogDensity target) : ILogDensity
    {
        private long _calls;

        public int CoordinateCount => target.CoordinateCount;
        internal long Calls => Interlocked.Read(ref _calls);

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            Interlocked.Increment(ref _calls);
            return target.Evaluate(position, gradient);
        }
    }
}
