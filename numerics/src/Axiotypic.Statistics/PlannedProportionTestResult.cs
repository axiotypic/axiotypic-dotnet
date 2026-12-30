// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>What to expect from a test of two proportions if the true proportions are given ones.</summary>
/// <remarks>
/// The result holds everything that it was calculated from, so that someone else can repeat it. Its text gives all of these
/// values.
/// </remarks>
public readonly record struct PlannedProportionTestResult
{
    /// <summary>Gets a description of the test, its direction and its level.</summary>
    public required string Test { get; init; }

    /// <summary>Gets the number of people, or other units, in each group.</summary>
    public required int Size { get; init; }

    /// <summary>Gets the true proportions that the plan assumes for the two populations.</summary>
    public required (double First, double Second) Proportions { get; init; }

    /// <summary>Gets whether the standard error comes from the two groups together.</summary>
    public required bool IsPooled { get; init; }

    /// <summary>Gets the p-value at or below which the result counts as significant.</summary>
    public required double Level { get; init; }

    /// <summary>
    /// Gets the chance of a significant result, in either direction. If the proportions are equal, this is the rate of false
    /// positives.
    /// </summary>
    public required double Power { get; init; }

    /// <summary>
    /// Gets the chance that the estimated difference has the wrong sign if it is significant. It is NaN if the proportions
    /// are equal or no result can be significant.
    /// </summary>
    /// <remarks>Gelman and Carlin (2014) call this the type S error rate.</remarks>
    public required double WrongSignRate { get; init; }

    /// <summary>
    /// Gets the average size of a significant difference, whatever its sign, as a multiple of the true one. It is NaN if the
    /// proportions are equal or no result can be significant.
    /// </summary>
    /// <remarks>
    /// Only differences that are far enough from zero are significant. In a small study of a small difference, that leaves
    /// mostly estimates that are too large. Gelman and Carlin (2014) call this the exaggeration ratio, or type M error.
    /// </remarks>
    public required double Exaggeration { get; init; }
}
