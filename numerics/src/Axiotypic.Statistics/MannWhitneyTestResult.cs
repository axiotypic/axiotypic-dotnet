// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>The result of a <see cref="MannWhitneyTest"/>.</summary>
/// <remarks>If a value of a sample is missing, the statistic and the p-value are NaN.</remarks>
public readonly record struct MannWhitneyTestResult
{
    /// <summary>
    /// Gets U for the first sample: the number of pairs, one value from each sample, in which the first sample has the
    /// larger value. A pair of equal values counts as half.
    /// </summary>
    /// <remarks>
    /// U is from 0 to the product of the two sample sizes. Divide it by that product to estimate the probability that a
    /// value from the first population is larger than one from the second, plus half the probability that they are equal.
    /// The U of the second sample is the product less this one.
    /// </remarks>
    public required double Statistic { get; init; }

    /// <summary>
    /// Gets the p-value. For a one-sided test, it is the probability of a U at least as far in the direction of
    /// <see cref="Alternative"/> as this one, if both samples come from the same distribution. For a two-sided test, it is
    /// twice the smaller of the two one-sided p-values, up to 1.
    /// </summary>
    /// <remarks>
    /// <see cref="Method"/> says whether the p-value is exact or an approximation. If values tie, the distribution of U can
    /// be asymmetric. Doubling can then differ from the probability of a U at least as far from its mean as this one.
    /// </remarks>
    public required double PValue { get; init; }

    /// <summary>
    /// Gets the alternative hypothesis. <see cref="AlternativeHypothesis.Greater"/> favors larger values in the first
    /// sample, and <see cref="AlternativeHypothesis.Less"/> favors smaller ones.
    /// </summary>
    public required AlternativeHypothesis Alternative { get; init; }

    /// <summary>
    /// Gets the calculation that the test used. It is never <see cref="RankTestMethod.Automatic"/>.
    /// </summary>
    public required RankTestMethod Method { get; init; }
}
