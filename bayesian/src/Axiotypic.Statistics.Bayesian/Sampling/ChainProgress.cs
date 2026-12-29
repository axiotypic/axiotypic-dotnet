// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>The last counts that one chain published. Counts measure work and cannot establish convergence.</summary>
public readonly record struct ChainProgress
{
    internal ChainProgress(ChainPhase phase, int warmup, int retained) =>
        (Phase, Warmup, Retained) = (phase, warmup, retained);

    /// <summary>Gets the phase when the chain published these counts.</summary>
    public ChainPhase Phase { get; }
    /// <summary>Gets the number of completed warm-up transitions.</summary>
    public int Warmup { get; }
    /// <summary>Gets the number of draws collected after warm-up.</summary>
    public int Retained { get; }
}
