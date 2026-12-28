// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Modeling;

/// <summary>The overall decision for a model check.</summary>
public enum ModelResult
{
    /// <summary>The specification passed the requested check.</summary>
    Pass,

    /// <summary>At least one requirement failed.</summary>
    Fail,

    /// <summary>No requirement failed, but some evidence could not be checked.</summary>
    Unverified,
}
