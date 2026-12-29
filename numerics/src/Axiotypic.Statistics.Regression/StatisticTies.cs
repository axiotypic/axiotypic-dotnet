// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>Decides when a simulated or permuted test statistic counts as equal to the observed one.</summary>
internal static class StatisticTies
{
    // Two data sets with the same statistic on paper give slightly different ones here, because a double holds a value
    // such as 2020.1 with a rounding error. The relative gap is a few times 1e-16, times the largest value over its
    // smallest step.

    /// <summary>The allowance between orders of the same responses, which share the same design.</summary>
    /// <remarks>
    /// A wider one would hide real differences. With an outlier in both the predictor and the response, most orders
    /// differ only slightly.
    /// </remarks>
    internal const double PermutationTolerance = 1e-10;

    /// <summary>The longest error of a permuted response that keeps its ties, in residual standard deviations of the full model.</summary>
    /// <remarks>
    /// An error of length d changes F by at most about 4d × max(1, F), and the allowance is 1e-10 × max(1, F). The rest is a
    /// margin of 25, because the residuals of a permuted response can be shorter than those of the original one.
    /// </remarks>
    internal const double LargestPermutationError = PermutationTolerance / 100;

    /// <summary>The allowance between simulated responses. Each has its own fits, which add rounding.</summary>
    internal const double BootstrapTolerance = 1e-8;

    /// <summary>Gets the lowest statistic that counts as at least as large as the observed one.</summary>
    internal static double GetCutoff(double observed, double tolerance)
    {
        return double.IsPositiveInfinity(observed) ? observed : observed - (tolerance * Math.Max(1.0, observed));
    }
}
