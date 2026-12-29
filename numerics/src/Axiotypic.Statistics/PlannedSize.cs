// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>The size that a study needs, with everything that it was calculated from.</summary>
public readonly record struct PlannedSize
{
    /// <summary>Gets a description of the test, its direction and its level, with the standard deviation if it has one.</summary>
    public required string Test { get; init; }

    /// <summary>Gets the probability to reach.</summary>
    public required double Target { get; init; }

    /// <summary>Gets the effect that the plan assumes, or null if it assumes a distribution or two proportions.</summary>
    public double? Effect { get; init; }

    /// <summary>Gets the proportions that the plan assumes for the two populations, or null for another test.</summary>
    public (double First, double Second)? Proportions { get; init; }

    /// <summary>Gets the distribution of the effect that the plan assumes, or null if it assumes no distribution.</summary>
    /// <remarks>The text of this result names the kind of distribution but not its parameters, so record those too.</remarks>
    public ContinuousDistribution? Effects { get; init; }

    /// <summary>Gets the smallest effect that counts as a success, or null if the plan assumes no distribution.</summary>
    public double? Relevant { get; init; }

    /// <summary>Gets whether there is a size and, if not, whether a larger search could find one.</summary>
    public required PlannedSizeStatus Status { get; init; }

    /// <summary>
    /// Gets the smallest size that reaches the target, or null if none up to <see cref="LargestSize"/> does. It is the number
    /// of values, of pairs, or of values in each group. Every larger study reaches the target too.
    /// </summary>
    public required int? Size { get; init; }

    /// <summary>
    /// Gets the probability at <see cref="Size"/> or, if there is no such size, at <see cref="LargestSize"/>.
    /// </summary>
    public required double Probability { get; init; }

    /// <summary>
    /// Gets the limit that the probability approaches as the study grows. If the target is at or above it, the target is out
    /// of reach.
    /// </summary>
    /// <remarks>
    /// No t-test exceeds it. A small test of two equal proportions can, because its rate of false positives is not exactly
    /// the level.
    /// </remarks>
    public required double Ceiling { get; init; }

    /// <summary>Gets the largest size that was considered.</summary>
    public required int LargestSize { get; init; }
}
