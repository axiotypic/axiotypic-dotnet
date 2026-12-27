// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Measurements.Numerics;

/// <summary>Why an input row was excluded from the output.</summary>
public enum ExclusionReason
{
    /// <summary>The caller did not select the row.</summary>
    NotSelected,
    /// <summary>The selected row lacked a value and the caller chose to omit it.</summary>
    Missing,
}
