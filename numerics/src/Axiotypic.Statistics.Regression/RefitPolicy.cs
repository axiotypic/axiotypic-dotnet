// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>How a bootstrap chooses optimizer controls for each observed model.</summary>
public enum RefitPolicy
{
    /// <summary>Use library defaults, retaining the likelihood, quadrature order and factorization for mixed models.</summary>
    LibraryDefaults,
    /// <summary>Reuse each observed fit's controls. Requires a recorded fit.</summary>
    InheritObserved,
    /// <summary>Use the caller's replacement settings.</summary>
    Explicit,
}
