// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Modeling;

/// <summary>Whether the specification supports the requested check.</summary>
public enum ModelStatus
{
    /// <summary>The check passed, possibly with advisories.</summary>
    Pass,
    /// <summary>At least one requirement failed.</summary>
    Fail,
    /// <summary>No requirement failed, but part of the model could not be verified.</summary>
    Unverified,
}
