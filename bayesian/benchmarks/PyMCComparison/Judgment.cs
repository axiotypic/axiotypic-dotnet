
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.PyMCComparison;

/// <summary>What the pairs of timings say about the new version.</summary>
internal enum Verdict
{
    /// <summary>The whole interval is above the limit.</summary>
    Slower,

    /// <summary>The interval holds the limit, so the timings cannot tell.</summary>
    Unclear,

    /// <summary>The whole interval is at or below the limit.</summary>
    WithinLimit,

    /// <summary>The whole interval is below 1 divided by the limit.</summary>
    Faster,
}

/// <summary>
/// The median of the ratios of new to old, one from each pair, with an interval for the true median. The ends of the
/// interval are two of the ratios, so it needs no assumption about the shape of the noise. If the pairs are independent,
/// each end is on the wrong side of the true median at most 2% of the time.
/// </summary>
internal sealed record Judgment(double Median, double Low, double High, Verdict Verdict)
{
    private const double Risk = 0.02;

    /// <summary>With fewer pairs, even the smallest ratio is above the true median more than 2% of the time.</summary>
    internal const int FewestPairs = 6;

    /// <param name="ratios">New divided by old, one for each pair. A ratio that is not a number is an error.</param>
    /// <param name="limit">The largest ratio to accept, such as 1.1 for a tenth slower.</param>
    internal static Judgment Of(IEnumerable<double> ratios, double limit)
    {
        var sorted = ratios.Order().ToArray();
        ArgumentOutOfRangeException.ThrowIfLessThan(sorted.Length, FewestPairs, nameof(ratios));
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        if (!double.IsFinite(limit) || !sorted.All(r => double.IsFinite(r) && r > 0))
        {
            throw new ArgumentException("The ratios and the limit must be positive and finite.", nameof(ratios));
        }

        var skip = Skip(sorted.Length);
        var (low, high) = (sorted[skip], sorted[^(skip + 1)]);
        return new((sorted[sorted.Length / 2] + sorted[(sorted.Length - 1) / 2]) / 2, low, high,
            low > limit ? Verdict.Slower
            : high < 1 / limit ? Verdict.Faster
            : high <= limit ? Verdict.WithinLimit
            : Verdict.Unclear);
    }

    // How many ratios to leave out at each end. Each one is above the true median with probability 1/2, so the number
    // below it is binomial, and the end is wrong when that number is at most Skip.
    private static int Skip(int count)
    {
        var term = Math.Pow(0.5, count);
        var total = term;
        var skip = -1;
        while (total <= Risk)
        {
            skip++;
            term *= (double)(count - skip) / (skip + 1);
            total += term;
        }

        return skip;
    }
}
