// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>The size that a study needs, with everything that it was calculated from.</summary>
public readonly record struct PlannedSize
{
    /// <summary>Gets a description of the test, its direction, its level and the standard deviation.</summary>
    public required string Test { get; init; }

    /// <summary>Gets the probability to reach.</summary>
    public required double Target { get; init; }

    /// <summary>Gets the effect that the plan assumes, or null if it assumes a distribution.</summary>
    public double? Effect { get; init; }

    /// <summary>Gets the distribution of the effect that the plan assumes, or null if it assumes one effect.</summary>
    /// <remarks>The text of this result names the kind of distribution but not its parameters, so record those too.</remarks>
    public ContinuousDistribution? Effects { get; init; }

    /// <summary>Gets the smallest effect that counts as a success, or null if the plan assumes one effect.</summary>
    public double? Relevant { get; init; }

    /// <summary>Gets whether there is a size and, if not, whether a larger search could find one.</summary>
    public required PlannedSizeStatus Status { get; init; }

    /// <summary>
    /// Gets the smallest size that reaches the target, or null if none up to <see cref="LargestSize"/> does. It is the number
    /// of values, of pairs, or of values in each group.
    /// </summary>
    public required int? Size { get; init; }

    /// <summary>
    /// Gets the probability at <see cref="Size"/> or, if there is no such size, at <see cref="LargestSize"/>.
    /// </summary>
    public required double Probability { get; init; }

    /// <summary>
    /// Gets a limit that no study exceeds, however large it is. If the target is at or above it, the target is out of reach.
    /// </summary>
    public required double Ceiling { get; init; }

    /// <summary>Gets the largest size that was considered.</summary>
    public required int LargestSize { get; init; }
}
