// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The probability and kind of interval for every row of a summary table.</summary>
/// <remarks>
/// For a 90% central interval, request a level of 0.9. The endpoints estimate
/// the 5th and 95th percentiles. With a skewed distribution a shortest interval
/// can be narrower because it can leave more probability in one tail.
/// </remarks>
public sealed class SummaryOptions
{
    /// <summary>Chooses an interval, by default the central 90%.</summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The level is outside (0, 1) or the interval kind is unknown.
    /// </exception>
    public SummaryOptions(double level = 0.9, SummaryInterval interval = SummaryInterval.Central)
    {
        CheckLevel(level);
        if (interval is not (SummaryInterval.Central or SummaryInterval.Shortest))
        {
            throw new ArgumentOutOfRangeException(nameof(interval));
        }

        Level = level;
        Interval = interval;
    }

    /// <summary>Gets the requested probability, which can be less than the mass covered by tied draws.</summary>
    public double Level { get; }

    /// <summary>Gets the rule for choosing the endpoints.</summary>
    public SummaryInterval Interval { get; }

    internal static void CheckLevel(double level)
    {
        if (level is not (> 0 and < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(level));
        }
    }
}
