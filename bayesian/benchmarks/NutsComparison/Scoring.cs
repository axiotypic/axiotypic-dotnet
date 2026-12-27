// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian.Comparison;

// Every decision is made on unrounded values. See docs/bayesian-nuts/Comparison.md for the fixed rules.
internal sealed record Moment(double Estimate, double Expected, double CombinedError)
{
    internal bool Passes => double.IsFinite(CombinedError) && CombinedError > 0
        && Math.Abs(Estimate - Expected) <= 5 * CombinedError;

    internal static Moment Measure(IReadOnlyList<double[]> chains, double expected, double referenceError)
    {
        double[] all = [.. chains.SelectMany(c => c)];
        var error = SpanPrimitives.StandardDeviation<double>(all) / Math.Sqrt(ChainDiagnostics.EffectiveSampleSize(chains));
        return new(SpanPrimitives.Mean<double>(all), expected, double.Hypot(error, referenceError));
    }
}

internal sealed record FunnelTails(double BelowMinus3, double BelowMinus6)
{
    // Phi(-1) and Phi(-2). A constant indicator has no useful sample-based standard error.
    internal bool Passes => Math.Abs(BelowMinus3 - 0.158655253931457) <= 0.04
        && Math.Abs(BelowMinus6 - 0.022750131948179) <= 0.015;

    internal static FunnelTails Measure(IReadOnlyList<double[]> chains)
    {
        var n = (double)chains.Sum(c => c.Length);
        return new(chains.Sum(c => c.Count(x => x < -3)) / n, chains.Sum(c => c.Count(x => x < -6)) / n);
    }
}

internal sealed record Score(string Name, Moment Mean, Moment MeanSquare, RankDiagnostics Ranks, FunnelTails? Tails)
{
    internal static Score Measure(Reference reference, IReadOnlyList<double[]> chains)
    {
        double[][] squared = [.. chains.Select(c => c.Select(x => x * x).ToArray())];
        return new(reference.Name, Moment.Measure(chains, reference.Mean, reference.MeanError),
            Moment.Measure(squared, reference.MeanSquare, reference.MeanSquareError),
            ChainDiagnostics.EvaluateRanks(chains), reference.Name == "omega" ? FunnelTails.Measure(chains) : null);
    }

    internal IEnumerable<string> Failures()
    {
        if (!Mean.Passes)
        {
            yield return $"{Name} mean";
        }

        if (!MeanSquare.Passes)
        {
            yield return $"{Name} mean square";
        }

        if (Tails is { Passes: false })
        {
            yield return $"{Name} tails";
        }

        if (!(Ranks.RankNormalizedRHat <= 1.01))
        {
            yield return $"{Name} R-hat";
        }

        if (Ranks.BulkEffectiveSampleSize is not (>= 400 and < double.PositiveInfinity))
        {
            yield return $"{Name} bulk ESS";
        }

        if (Ranks.TailEffectiveSampleSize is not (>= 400 and < double.PositiveInfinity))
        {
            yield return $"{Name} tail ESS";
        }
    }
}
