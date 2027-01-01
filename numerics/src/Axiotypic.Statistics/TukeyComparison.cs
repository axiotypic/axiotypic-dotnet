// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>The comparison of two group means in a <see cref="TukeyTestResult"/>.</summary>
public readonly record struct TukeyComparison
{
    /// <summary>Gets the position of the first group in the list that was tested, starting at zero.</summary>
    public required int First { get; init; }

    /// <summary>Gets the position of the second group, which is always after <see cref="First"/>.</summary>
    public required int Second { get; init; }

    /// <summary>Gets the mean of the first group less the mean of the second.</summary>
    public required double Difference { get; init; }

    /// <summary>
    /// Gets the estimated standard deviation of <see cref="Difference"/> across repeated samples of the same sizes. It
    /// comes from the variance within all the groups together.
    /// </summary>
    public required double StandardError { get; init; }

    /// <summary>
    /// Gets the p-value, adjusted for the number of groups. It is NaN if no group has any spread and the two means are equal.
    /// </summary>
    /// <remarks>
    /// If all the group means are equal, the chance that any pair has a p-value of 0.05 or less is at most 5%.
    /// </remarks>
    public required double PValue { get; init; }

    /// <summary>
    /// Gets the confidence interval for the difference between the two population means. All the intervals of a result
    /// contain the true differences together with at least the probability <see cref="TukeyTestResult.Level"/>.
    /// </summary>
    public required (double Lower, double Upper) ConfidenceInterval { get; init; }
}
