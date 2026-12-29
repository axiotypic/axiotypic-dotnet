// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>The last phase a chain reported. Read the run status separately if sampling stopped early.</summary>
public enum ChainPhase
{
    /// <summary>The chain has yet to start warm-up.</summary>
    Waiting,
    /// <summary>The chain is tuning the sampler.</summary>
    Warmup,
    /// <summary>Warm-up has finished and the chain is collecting draws.</summary>
    Sampling,
    /// <summary>The chain has collected all its draws.</summary>
    Completed,
}
