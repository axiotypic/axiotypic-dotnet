// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>What the model guarantees when a table is summed over some axes.</summary>
public enum CollapseStatus
{
    /// <summary>The sampling plan, support, levels or offset lie outside the scope of the check.</summary>
    Unknown,
    /// <summary>The requested property holds for every positive mean table in the model.</summary>
    Preserved,
    /// <summary>The model allows the requested property to fail. It may still hold for particular means.</summary>
    NotGuaranteed,
}
