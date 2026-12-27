// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Modeling;

/// <summary>How a diagnostic affects the result.</summary>
public enum ModelSeverity
{
    /// <summary>The check fails.</summary>
    Failure,

    /// <summary>The evidence is incomplete.</summary>
    Unverified,

    /// <summary>The finding allows the check to pass.</summary>
    Advisory,
}
