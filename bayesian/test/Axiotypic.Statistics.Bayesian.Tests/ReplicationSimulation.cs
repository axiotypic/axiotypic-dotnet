// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;
using static Axiotypic.Statistics.Bayesian.ReplicationFixture;

namespace Axiotypic.Statistics.Bayesian;

// The independent unit is the entire fit. Draws within one fit never count as independent repetitions.
internal static class ReplicationSimulation
{
    internal const int Repeats = 32;
    internal const int DrawCount = 8000;
    internal const double Alpha = 0.05;

    /// <summary>The limits of the sampler that ReferenceValues/README.md sets before sampling. Each fit has four chains.</summary>
    internal static SamplingCheckOptions Limits { get; } = new(maxRHat: 1.02, minEssPerChain: 100, minEbfmi: 0.3, maxDivergencesPerChain: 0,
        maxDepthHitsPerChain: 0);

    internal static double Critical => new StudentTDistribution(Repeats - 1).UpperQuantile(Alpha / 24);
    internal sealed record Pair(ulong Original, ulong Replication);
    internal sealed record Fit(ulong Seed, double[] Values, int Divergences, int DepthHits, double[] Energy,
        ElementSummary[] Diagnostics, string? Failure);
    internal sealed record Repeat(Fit Original, Fit Replication, double[] Change, string? Failure)
    {
        internal double[] Values => [.. Original.Values, .. Replication.Values, .. Change];
    }

    internal sealed record CheckResult(string Target, double Reference, double Sensitivity, double BiasAllowance,
        double MaximumError, double Mean, double Spread, double Error, string Decision);

    internal static Pair[] Schedule() =>
        [.. Enumerable.Range(0, Repeats).Select(i => new Pair((ulong)(10000 + 2 * i), (ulong)(10001 + 2 * i)))];

    // Every fit uses the same operation, run zero and chains 0 through 3, so equal seeds overlap.
    internal static bool Disjoint(Pair[] pairs)
    {
        var seeds = new HashSet<ulong> { OriginalSeed, ReplicationSeed };
        return pairs.Length == Repeats && pairs.All(p => seeds.Add(p.Original) && seeds.Add(p.Replication));
    }

    internal static (double Mean, double Spread, double Error) Moments(double[] values)
    {
        // Center before summing. Averaging 32 copies of 0.9 can otherwise invent a nonzero spread.
        var origin = values[0];
        var shift = values.Average(x => x - origin);
        var squares = 0d;
        foreach (var value in values)
        {
            var residual = (value - origin) - shift;
            squares += residual * residual;
        }

        var spread = Math.Sqrt(squares / (values.Length - 1));
        return (origin + shift, spread, spread / Math.Sqrt(values.Length));
    }

    // Each row of the product is sorted. Count a whole prefix at a time using the actual rounded differences.
    // Bisection over ordered binary64 values finds an exact order statistic without storing 64 million doubles.
    internal static double[] Product(double[] original, double[] replication)
    {
        var a = original.Order().ToArray();
        var b = replication.Order().ToArray();
        var total = (long)a.Length * b.Length;
        long Count(double limit)
        {
            long count = 0;
            var j = 0;
            foreach (var x in a)
            {
                while (j < b.Length && b[j] - x <= limit)
                {
                    j++;
                }

                count += j;
            }

            return count;
        }

        static long Flip(long bits) => bits < 0 ? bits ^ long.MaxValue : bits;
        double Select(long index)
        {
            var low = Flip(BitConverter.DoubleToInt64Bits(b[0] - a[^1]));
            var high = Flip(BitConverter.DoubleToInt64Bits(b[^1] - a[0]));
            while (low < high)
            {
                var middle = low + (long)(((Int128)high - low) / 2);
                if (Count(BitConverter.Int64BitsToDouble(Flip(middle))) > index)
                {
                    high = middle;
                }
                else
                {
                    low = middle + 1;
                }
            }

            return BitConverter.Int64BitsToDouble(Flip(low));
        }

        double Quantile(double p)
        {
            var position = (total - 1) * p;
            var index = (long)position;
            var lower = Select(index);
            return lower + (position - index) * (Select((long)Math.Ceiling(position)) - lower);
        }

        return [b.Average() - a.Average(), (total - Count(0)) / (double)total, Quantile(0.025), Quantile(0.975)];
    }

    internal static string? Problem(Fit fit)
    {
        if (fit.Failure is not null)
        {
            return fit.Failure;
        }

        if (fit.Divergences != 0 || fit.DepthHits != 0 || fit.Energy.Length != 4 ||
            fit.Energy.Any(e => !double.IsFinite(e) || e < Limits.MinEbfmi) || fit.Diagnostics.Length != 7 ||
            fit.Diagnostics.Any(d => !(d.RankNormalizedRHat > 0 && d.RankNormalizedRHat <= Limits.MaxRHat &&
                d.BulkEffectiveSampleSize >= 4 * Limits.MinEssPerChain && d.TailEffectiveSampleSize >= 4 * Limits.MinEssPerChain)))
        {
            return "Sampler diagnostics";
        }

        return fit.Values.Length != 4 || fit.Values.Any(x => !double.IsFinite(x)) ||
            Math.Round(Math.Min(fit.Values[1], 1 - fit.Values[1]) * DrawCount) < 5 ? "Insufficient event information" : null;
    }

    internal static Repeat Run(Pair pair, Func<Model, NutsOptions, Posterior> sample, string quantity = "theta")
    {
        (Fit Record, double[] Values) Collect(bool replication, ulong seed)
        {
            try
            {
                var result = Analyze(replication, seed, replication ? pair.Original : null, sample);
                var draws = result.Draws ?? throw new InvalidOperationException(result.Reason);
                var theta = draws[quantity];
                double[] values = [theta.Summary().Mean, theta.Probability(t => t > 0),
                    theta.Quantile(0.025), theta.Quantile(0.975)];
                var valid = draws.Seed == seed && draws.Chains == 4 && draws.Draws == 2000 && draws.Options.Warmup == 1000;
                var fit = new Fit(draws.Seed, values, draws.Divergences, draws.MaximumDepthHits,
                    [.. Enumerable.Range(0, draws.Chains).Select(draws.Ebfmi)], [.. draws.Summary(0.95)],
                    valid ? null : "Wrong seed or draw budget");
                return (fit, theta.Draws());
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                return (new Fit(seed, [], 0, 0, [], [], error.ToString()), []);
            }
        }

        var first = Collect(false, pair.Original);
        var second = Collect(true, pair.Replication);
        var failure = Problem(first.Record) ?? Problem(second.Record);
        double[] change = first.Values.Length == 0 || second.Values.Length == 0 ? [] : Product(first.Values, second.Values);
        return new(first.Record, second.Record, change, failure);
    }

    internal static CheckResult[] Screen(Repeat[] runs)
    {
        if (runs.Any(r => r.Failure is not null || Problem(r.Original) is not null || Problem(r.Replication) is not null) ||
            !Disjoint([.. runs.Select(r => new Pair(r.Original.Seed, r.Replication.Seed))]))
        {
            return [];
        }

        return Compare([.. runs.Select(r => r.Values)], Reference("main"), Sensitivity());
    }

    internal static CheckResult[] Compare(double[][] rows, double[] reference, double[] sensitivity)
    {
        if (rows.Length != Repeats || rows.Any(r => r.Length != 12 || r.Any(v => !double.IsFinite(v))))
        {
            return [];
        }

        var checks = new List<CheckResult>();
        string[] cohorts = ["original", "replication", "change"];
        string[] statistics = ["mean", "positive", "lower", "upper"];
        var critical = Critical;
        for (var i = 0; i < 12; i++)
        {
            var series = rows.Select(r => r[i]).ToArray();
            var (mean, spread, error) = Moments(series);
            var name = cohorts[i / 4] + "-" + statistics[i % 4];
            var maximum = (i % 4) switch { 0 => 0.012, 1 => 0.006, _ => 0.035 };
            var bias = i % 4 >= 2 ? 0.01 : 0;
            var resolved = error > 0 && error <= maximum && (i % 4 != 1 || series.All(p => p is > 0 and < 1));
            var within = Math.Abs(mean - reference[i]) <= sensitivity[i] + bias + critical * error;
            checks.Add(new(name, reference[i], sensitivity[i], bias, maximum, mean, spread, error,
                !resolved ? "Unresolved" : within ? "Pass" : "Investigate"));
        }

        return [.. checks];
    }

    internal static double[] Sensitivity()
    {
        var main = Reference("main");
        var coarse = Reference("coarse");
        var wide = Reference("wide");
        return [.. main.Select((v, i) => Math.Max(Math.Abs(v - coarse[i]), Math.Abs(v - wide[i])))];
    }
}
