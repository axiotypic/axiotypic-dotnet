// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Distributions;

namespace Axiotypic.Numerics.Statistics;

/// <summary>Two-sided normal approximations for a binomial proportion, with no continuity correction.</summary>
/// <remarks>Supply a positive trial count and a central confidence level strictly between zero and one.</remarks>
public static class ProportionInterval
{
    /// <summary>Returns the untruncated Wald interval. It can cross zero or one and collapses at either endpoint.</summary>
    public static (double Lower, double Upper) Wald(int successes, int trials, double level = 0.95)
    {
        var z = Critical(successes, trials, level);
        var p = (double)successes / trials;
        var q = (double)(trials - successes) / trials;
        var halfWidth = z * Math.Sqrt(p * q / trials);
        return (p - halfWidth, p + halfWidth);
    }

    /// <summary>Returns the Wilson interval by inverting the binomial score inequality, including at zero and all successes.</summary>
    public static (double Lower, double Upper) Wilson(int successes, int trials, double level = 0.95)
    {
        var z = Critical(successes, trials, level);
        var square = z * z;
        var p = (double)successes / trials;
        var center = successes + square / 2;
        var spread = z * Math.Sqrt(p * (trials - successes) + square / 4);
        // Use the product of the quadratic roots to avoid subtracting nearly equal values at the lower end.
        var lower = successes == 0 ? 0 : p * (successes / (center + spread));
        var upper = successes == trials ? 1 : (center + spread) / (trials + square);
        return (lower, upper);
    }

    /// <summary>Forms a Wald interval on the empirical log odds and transforms its limits back to probabilities.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The sample has no successes or no failures, so the log odds are undefined.</exception>
    public static (double Lower, double Upper) Logit(int successes, int trials, double level = 0.95)
    {
        var z = Critical(successes, trials, level);
        if (successes == 0 || successes == trials)
            throw new ArgumentOutOfRangeException(nameof(successes), successes, "The log odds need both successes and failures.");

        var failures = trials - successes;
        var logOdds = Math.Log((double)successes / failures);
        var halfWidth = z * Math.Sqrt(1.0 / successes + 1.0 / failures);
        return (Probability(logOdds - halfWidth), Probability(logOdds + halfWidth));
    }

    private static double Probability(double logOdds)
    {
        var tail = Math.Exp(-Math.Abs(logOdds));
        return (logOdds < 0 ? tail : 1) / (1 + tail);
    }

    private static double Critical(int successes, int trials, double level)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(trials);
        ArgumentOutOfRangeException.ThrowIfNegative(successes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(successes, trials);
        return NormalDistribution.Standard.GetInterval(level).Upper;
    }
}
