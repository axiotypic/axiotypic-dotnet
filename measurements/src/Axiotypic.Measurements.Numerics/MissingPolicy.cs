// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Measurements.Numerics;

/// <summary>How a selected row without a stored value affects a projection.</summary>
public enum MissingPolicy
{
    /// <summary>Fail at the first missing row.</summary>
    Reject,
    /// <summary>Exclude missing rows and report their original indices.</summary>
    Omit,
    /// <summary>Keep the row with a separate validity bit and a domain-valid default placeholder.</summary>
    Preserve,
}
