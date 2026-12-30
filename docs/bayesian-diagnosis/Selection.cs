// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;

namespace DiagnosisTrial;

/// <summary>A search for the best of many predictors, where the response is noise and none of them helps.</summary>
internal static class Selection
{
    internal const string Header = "seed,candidates,estimatedGain,estimatedGainError,gainOnNewRows";
    private const int Rows = 40;
    private static readonly int[] s_candidates = [1, 5, 10, 20, 40];

    internal static string[] Search(int first, int count) => Trial.Run(Enumerable.Range(first, count), seed =>
    {
        var r = new Philox((ulong)(6_000_000 + seed));
        double[] Vector() => [.. Enumerable.Range(0, Rows).Select(_ => NormalDistribution.Standard.Sample(r))];
        var y = Vector();
        var baseline = Fit(y, null, seed);
        var all = Enumerable.Range(0, 40).Select(_ => Fit(y, Vector(), seed)).ToArray();
        return string.Join('\n', s_candidates.Select(k =>
        {
            var best = all.Take(k).MaxBy(f => f.Score.Elpd);
            var gap = ModelComparison.Compare(baseline.Score, best.Score);
            var gain = NewRows(best.Draws, seed) - NewRows(baseline.Draws, seed);
            return FormattableString.Invariant(
                $"{seed},{k},{best.Score.Elpd - baseline.Score.Elpd:F3},{gap.StandardError:F3},{gain:F3}");
        }));
    });

    private static (PredictiveScore Score, (double A, double B, double S)[] Draws) Fit(double[] y, double[]? x, int seed)
    {
        var m = new Model();
        var a = m.Parameter("a", new Normal(0, 1));
        var b = x is null ? null : m.Parameter("b", new Normal(0, 1));
        var s = m.Parameter("s", new HalfNormal(1));
        m.Observe("y", new Normal(x is null ? a : a + b! * Expr.Constant(x), s), y);
        var fit = m.Sample(new NutsOptions((ulong)seed) { MaxDegreeOfParallelism = 1, Warmup = 300, Draws = 500 });
        double[] intercept = fit["a"].Draws(), sd = fit["s"].Draws(), slope = x is null ? new double[sd.Length] : fit["b"].Draws();
        return (m.LogLikelihood(fit, "y").Loo(), [.. intercept.Select((v, i) => (v, slope[i], sd[i])).Where((_, i) => i % 10 == 0)]);
    }

    // The log score of 4,000 new rows, scaled to the 40 rows of the fit.
    private static double NewRows((double A, double B, double S)[] draws, int seed)
    {
        const int Count = 4000;
        var r = new Philox(77_000_000 + (ulong)seed);
        double total = 0;
        for (var i = 0; i < Count; i++)
        {
            double y = NormalDistribution.Standard.Sample(r), x = NormalDistribution.Standard.Sample(r), density = 0;
            foreach (var (a, b, s) in draws)
            {
                density += Math.Exp(-0.5 * Math.Pow((y - a - b * x) / s, 2)) / s;
            }

            total += Math.Log(density / draws.Length / Math.Sqrt(2 * Math.PI));
        }

        return total / Count * Rows;
    }
}
