// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>How a bootstrap chooses optimizer controls for each observed model.</summary>
/// <remarks>
/// The policy selects how to solve each resampled model. It does not change which rows or responses
/// are sampled. Direct Gaussian least squares has no iteration settings and accepts only library defaults.
/// </remarks>
public enum RefitPolicy
{
    /// <summary>Use library defaults, retaining the likelihood, quadrature order and factorization for mixed models.</summary>
    LibraryDefaults,
    /// <summary>Reuse each observed fit's controls. Requires a recorded fit.</summary>
    InheritObserved,
    /// <summary>Use the caller's replacement settings.</summary>
    Explicit,
}
