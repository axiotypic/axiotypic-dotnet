// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>
/// Estimates a two-sided confidence interval for the probability of success in independent trials with a common
/// success probability. The methods use normal approximations without a continuity correction.
/// </summary>
/// <remarks>
/// The default level of 0.95 targets 95% coverage. Imagine repeating the experiment many times and constructing an
/// interval each time. The target is for 95% of those intervals to contain the true probability. Actual coverage
/// depends on the method, sample size and true probability.
/// </remarks>
public static class ProportionInterval
{
    /// <summary>
    /// Returns the sample proportion plus or minus a multiple of its estimated standard error. This Wald interval can
    /// extend beyond [0, 1] and has zero width with no successes or no failures.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The trial count must be positive and the number of successes
    /// must be between zero and the trial count, inclusive. The confidence level must be
    /// strictly between zero and one.</exception>
    public static (double Lower, double Upper) Wald(int successes, int trials, double level = 0.95)
    {
        var z = Critical(successes, trials, level);
        var p = (double)successes / trials;
        var q = (double)(trials - successes) / trials;
        var halfWidth = z * Math.Sqrt(p * q / trials);
        return (p - halfWidth, p + halfWidth);
    }

    /// <summary>
    /// Returns the Wilson interval, the set of success probabilities compatible with the data under a two-sided score
    /// test. It stays within [0, 1] and still has width with no successes or no failures.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The trial count must be positive and the number of successes
    /// must be between zero and the trial count, inclusive. The confidence level must be
    /// strictly between zero and one.</exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// var interval = ProportionInterval.Wilson(successes: 0, trials: 10);
    /// // The 95% interval runs from 0 to about 0.278.
    /// </code>
    /// Ten trials without a success still leave room for a positive success probability.
    /// </example>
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

    /// <summary>
    /// Computes a Wald interval for the log odds, <c>ln(successes / failures)</c>, then converts both limits
    /// back to probabilities.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Both successes and failures are required. The confidence
    /// level must be strictly between zero and one.</exception>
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
