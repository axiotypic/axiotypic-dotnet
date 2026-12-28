// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>The meaning of the supplied limits of a band. Plot does not estimate the limits.</summary>
public sealed record BandInterval
{
    /// <summary>Describes the interval, its nominal level and the set of positions it covers.</summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The level is not strictly between zero and one, or a choice is unknown.
    /// </exception>
    public BandInterval(IntervalKind kind, double level, IntervalCoverage coverage)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Choose a known interval kind.");
        }

        if (!(level > 0 && level < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, "Give a level strictly between zero and one.");
        }

        if (!Enum.IsDefined(coverage))
        {
            throw new ArgumentOutOfRangeException(nameof(coverage), coverage, "Choose pointwise or simultaneous coverage.");
        }

        Kind = kind;
        Level = level;
        Coverage = coverage;
    }

    /// <summary>Gets what the limits describe.</summary>
    public IntervalKind Kind { get; }

    /// <summary>Gets the nominal level as a fraction, such as 0.95.</summary>
    public double Level { get; }

    /// <summary>Gets whether the level applies separately at each position or jointly across the band.</summary>
    public IntervalCoverage Coverage { get; }
}
