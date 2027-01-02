// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>The result of a <see cref="WilcoxonSignedRankTest"/>.</summary>
/// <remarks>
/// If a difference is missing, both rank sums and the p-value are NaN. Otherwise the two rank sums add up to
/// n(n + 1)/2, where n is the number of differences that are not zero.
/// </remarks>
public readonly record struct WilcoxonSignedRankTestResult
{
    /// <summary>Gets the sum of the ranks of the positive differences.</summary>
    /// <remarks>
    /// The smallest size has rank 1. Equal sizes share the average of their ranks, so a sum can end in a half.
    /// </remarks>
    public required double PositiveRankSum { get; init; }

    /// <summary>Gets the sum of the ranks of the negative differences. It is not negative itself.</summary>
    public required double NegativeRankSum { get; init; }

    /// <summary>
    /// Gets the p-value. For a one-sided test, it is the probability of a <see cref="PositiveRankSum"/> at least as far
    /// in the direction of <see cref="Alternative"/> as this one, if the differences are symmetric about zero. For a
    /// two-sided test, it is twice the smaller of the two one-sided p-values, up to 1.
    /// </summary>
    /// <remarks><see cref="Method"/> says whether the p-value is exact or an approximation.</remarks>
    public required double PValue { get; init; }

    /// <summary>
    /// Gets the alternative hypothesis. <see cref="AlternativeHypothesis.Greater"/> favors positive differences, and
    /// <see cref="AlternativeHypothesis.Less"/> favors negative ones.
    /// </summary>
    public required AlternativeHypothesis Alternative { get; init; }

    /// <summary>
    /// Gets the calculation that the test used. It is never <see cref="RankTestMethod.Automatic"/>.
    /// </summary>
    public required RankTestMethod Method { get; init; }
}
