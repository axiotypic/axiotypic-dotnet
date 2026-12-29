// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>Says whether a search for the size of a study found one and, if not, whether a larger search could.</summary>
public enum PlannedSizeStatus
{
    /// <summary>A default-initialized result.</summary>
    NotStarted,

    /// <summary>The search found the smallest size that reaches the target.</summary>
    Found,

    /// <summary>The target can be reached, but only by a study that is larger than the largest size considered.</summary>
    LargestSizeTooSmall,

    /// <summary>No study reaches the target, however large it is.</summary>
    OutOfReach,
}
