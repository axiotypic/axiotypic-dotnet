// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Observations;

/// <summary>The instant or half-open interval to which an observation applies.</summary>
public sealed record EffectiveTime
{
    private EffectiveTime(DateTimeOffset start, DateTimeOffset? end)
    {
        Start = start;
        End = end;
    }

    /// <summary>The instant or inclusive start of the interval, retaining the supplied offset.</summary>
    public DateTimeOffset Start { get; }

    /// <summary>The exclusive end of the interval, or null for an instant.</summary>
    public DateTimeOffset? End { get; }

    /// <summary>Whether the effective time is a single instant.</summary>
    public bool IsInstant => End is null;

    /// <summary>Specifies a single instant.</summary>
    public static EffectiveTime At(DateTimeOffset instant) => new(instant, null);

    /// <summary>Specifies an interval ordered by absolute time.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The end is at or before the start.</exception>
    public static EffectiveTime During(DateTimeOffset start, DateTimeOffset end)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(end, start);
        return new EffectiveTime(start, end);
    }
}
