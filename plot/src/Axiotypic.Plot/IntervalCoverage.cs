// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>Where the stated interval level applies.</summary>
public enum IntervalCoverage
{
    /// <summary>Separately at each position.</summary>
    Pointwise,

    /// <summary>Jointly across the positions of the band.</summary>
    Simultaneous,
}
