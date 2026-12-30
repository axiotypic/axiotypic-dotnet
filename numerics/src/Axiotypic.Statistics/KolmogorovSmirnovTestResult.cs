// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>The result of a <see cref="KolmogorovSmirnovTest"/>.</summary>
/// <remarks>
/// A gap is the share of the first sample at or below a value, less the share of the second sample at or below it.
/// </remarks>
public readonly record struct KolmogorovSmirnovTestResult
{
    /// <summary>
    /// Gets the size of the largest gap in the direction of <see cref="Alternative"/>, from 0 to 1. It is 0 if no gap has
    /// that direction.
    /// </summary>
    public required double Statistic { get; init; }

    /// <summary>
    /// Gets the smallest observed value at which the gap is as large as <see cref="Statistic"/>, rounded to a
    /// <see cref="double"/>. It is NaN if the statistic is 0.
    /// </summary>
    public required double Location { get; init; }

    /// <summary>
    /// Gets 1 if the first sample has the larger share at or below <see cref="Location"/>, -1 if the second sample has,
    /// and 0 if the statistic is 0.
    /// </summary>
    public required int Sign { get; init; }

    /// <summary>
    /// Gets the probability of a statistic at least this large if both samples come from the same distribution. It is
    /// approximate unless <see cref="IsExact"/> is true.
    /// </summary>
    public required double PValue { get; init; }

    /// <summary>Gets the alternative hypothesis, which says which gaps count.</summary>
    public required AlternativeHypothesis Alternative { get; init; }

    /// <summary>Gets whether the p-value counts every way to share out the observations between the samples.</summary>
    public required bool IsExact { get; init; }

    /// <summary>
    /// Gets whether any two observations are equal, in one sample or across both. An exact p-value allows for ties. An
    /// approximate one does not, and is then usually too large.
    /// </summary>
    public required bool HasTies { get; init; }
}
