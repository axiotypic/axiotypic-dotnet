// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Modeling;

/// <summary>How a diagnostic affects the result of a check.</summary>
public enum ModelSeverity
{
    /// <summary>The finding prevents a pass.</summary>
    Failure,
    /// <summary>The check could not verify this part of the specification.</summary>
    Unverified,
    /// <summary>The finding leaves a pass in place.</summary>
    Advisory,
}
