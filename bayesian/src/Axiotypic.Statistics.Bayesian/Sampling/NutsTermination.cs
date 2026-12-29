// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>Why a No-U-Turn trajectory stopped expanding.</summary>
public enum NutsTermination
{
    /// <summary>A balanced subtree or the full trajectory turned back.</summary>
    Turning,
    /// <summary>A leapfrog step failed or the Hamiltonian increased beyond the threshold.</summary>
    Divergence,
    /// <summary>The configured number of doublings completed without another stopping condition.</summary>
    MaximumDepth,
}
