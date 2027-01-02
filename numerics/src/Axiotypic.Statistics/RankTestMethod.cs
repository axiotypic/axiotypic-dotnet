// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>Says how a rank test calculates its p-value.</summary>
/// <remarks>
/// A rank statistic changes in steps, and a normal distribution has none. The continuity correction starts the tail
/// half a unit earlier. Without ties, that is half a step. With ties the steps can be much larger, but the correction
/// stays the same. The corrected p-value is never smaller than the uncorrected one.
/// </remarks>
public enum RankTestMethod
{
    /// <summary>
    /// <see cref="Exact"/> if the samples are small enough, and otherwise <see cref="NormalWithContinuityCorrection"/>.
    /// The result names the one that the test used.
    /// </summary>
    Automatic = 0,

    /// <summary>
    /// Counts every way to assign the group labels to the observed values or, in a test of paired differences, the
    /// signs to their sizes. Equal values need no approximation.
    /// </summary>
    Exact = 1,

    /// <summary>A normal approximation with a variance that allows for ties, and the continuity correction.</summary>
    NormalWithContinuityCorrection = 2,

    /// <summary>A normal approximation with a variance that allows for ties, and no continuity correction.</summary>
    NormalWithoutContinuityCorrection = 3,
}
