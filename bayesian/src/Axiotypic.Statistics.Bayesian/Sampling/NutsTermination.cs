// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>Why a No-U-Turn trajectory stopped expanding.</summary>
/// <remarks>
/// Turning is the usual stopping rule. A divergence signals difficulty following the
/// path accurately and can indicate missed regions of the distribution. Hitting the
/// depth limit means the sampler ran out of allowed steps before another stopping
/// condition occurred. Repeated hits can mean that exploration is inefficient.
/// </remarks>
public enum NutsTermination
{
    /// <summary>A balanced subtree or the full trajectory turned back.</summary>
    Turning,
    /// <summary>A leapfrog step failed or the Hamiltonian increased beyond the threshold.</summary>
    Divergence,
    /// <summary>The configured number of doublings completed without another stopping condition.</summary>
    MaximumDepth,
}
