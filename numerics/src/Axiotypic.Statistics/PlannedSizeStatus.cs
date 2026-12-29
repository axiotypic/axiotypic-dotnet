// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>Says whether a search for the size of a study found one and, if not, whether a larger search could.</summary>
public enum PlannedSizeStatus
{
    /// <summary>A default-initialized result.</summary>
    NotStarted,

    /// <summary>The search found the smallest size that reaches the target, and every larger study reaches it too.</summary>
    Found,

    /// <summary>
    /// A study can reach the target so that every larger one does too, but only if it is larger than the largest size
    /// considered.
    /// </summary>
    LargestSizeTooSmall,

    /// <summary>
    /// There is no size from which every larger study reaches the target. A small study of two equal proportions can still
    /// reach it, because its rate of false positives is not exactly the level.
    /// </summary>
    OutOfReach,

    /// <summary>
    /// The search stopped before it could show that every larger study reaches the target. This happens only in a plan of two
    /// proportions, for a target close to the level or for groups of many millions.
    /// </summary>
    Undecided,
}
