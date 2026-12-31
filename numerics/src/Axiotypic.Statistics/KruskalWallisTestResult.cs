// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>The result of a <see cref="KruskalWallisTest"/>.</summary>
public readonly record struct KruskalWallisTestResult
{
    /// <summary>
    /// Gets the statistic H, corrected for ties. It is zero if every sample has the same mean rank, and NaN if all values
    /// are equal.
    /// </summary>
    public required double Statistic { get; init; }

    /// <summary>Gets the degrees of freedom, which are one fewer than the number of samples.</summary>
    public required int DegreesOfFreedom { get; init; }

    /// <summary>
    /// Gets the approximate probability of a statistic at least as large as this one if the null hypothesis is true. It is
    /// NaN if all values are equal.
    /// </summary>
    public required double PValue { get; init; }

    /// <summary>
    /// Gets the number of values in the smallest sample. Small samples can make the chi-squared approximation unreliable.
    /// Five is a common rule of thumb.
    /// </summary>
    public required int SmallestSampleSize { get; init; }
}
