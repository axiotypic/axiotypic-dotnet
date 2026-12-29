// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>The result of a <see cref="ChiSquaredTest"/>.</summary>
public readonly record struct ChiSquaredTestResult
{
    /// <summary>Gets Pearson's chi-squared statistic, which is zero if every count is the expected one.</summary>
    public required double Statistic { get; init; }

    /// <summary>Gets the degrees of freedom.</summary>
    public required int DegreesOfFreedom { get; init; }

    /// <summary>
    /// Gets the probability of a statistic at least as large as this one if the null hypothesis is true.
    /// </summary>
    public required double PValue { get; init; }

    /// <summary>
    /// Gets the smallest expected count under the null hypothesis. Small expected counts can make the chi-squared
    /// approximation unreliable. Five is a common rule of thumb.
    /// </summary>
    public required double SmallestExpectedCount { get; init; }
}
