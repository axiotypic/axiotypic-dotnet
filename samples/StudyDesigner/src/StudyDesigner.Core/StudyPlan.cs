// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Statistics;

namespace StudyDesigner.Core;

/// <summary>What a study with a t test can be expected to find.</summary>
public sealed record StudyPlan
{
    /// <summary>The inputs that these results belong to.</summary>
    public required StudyInputs Inputs { get; init; }

    /// <summary>The planned study, if the gain is exactly the one that is expected.</summary>
    public required PlannedTTestResult Planned { get; init; }

    /// <summary>How precise the planned study could be. Only a regression has more than one precision.</summary>
    internal ImmutableArray<StudyPrecision> Precisions { get; init; } = StudyPrecision.Usual;

    /// <summary>
    /// An estimate above this counts as a gain, if the study finds the planned standard deviation. The test uses the one that the
    /// study finds, so the limit of a small study can be far from this.
    /// </summary>
    public required double CriticalEstimate { get; init; }

    /// <summary>The gain that the planned study finds with the target chance.</summary>
    public required double SmallestGain { get; init; }

    /// <summary>The size that gives the target power.</summary>
    public required PlannedSize SizeForPower { get; init; }

    /// <summary>The probability of success of the planned study, or null if the gain is not uncertain.</summary>
    public double? ProbabilityOfSuccess { get; init; }

    /// <summary>The size that gives the target probability of success, or null if the gain is not uncertain.</summary>
    public PlannedSize? SizeForSuccess { get; init; }

    /// <summary>The share of the plausible gains that are not gains. It is zero if the gain is not uncertain.</summary>
    public double ShareBelowZero { get; init; }

    /// <summary>The chances by size.</summary>
    public required ImmutableArray<SizePoint> BySize { get; init; }

    /// <summary>A smaller standard deviation than planned, for comparison.</summary>
    public required double SmallerSpread { get; init; }

    /// <summary>A larger standard deviation than planned, for comparison.</summary>
    public required double LargerSpread { get; init; }

    /// <summary>The power of the planned study if the scores vary by <see cref="LargerSpread"/>.</summary>
    public required double PowerWithLargerSpread { get; init; }

    /// <summary>The power by gain.</summary>
    public required ImmutableArray<GainPoint> ByGain { get; init; }

    /// <summary>The plausible gains, or empty if the gain is not uncertain.</summary>
    public ImmutableArray<PlausibleGain> PlausibleGains { get; init; } = [];
}
