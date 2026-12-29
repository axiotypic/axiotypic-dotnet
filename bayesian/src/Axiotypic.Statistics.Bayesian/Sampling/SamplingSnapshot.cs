// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>An immutable reading of one recorded run. Different chains can report at different times.</summary>
public sealed class SamplingSnapshot
{
    internal SamplingSnapshot(SamplingStatus status, ImmutableArray<ChainProgress> chains) =>
        (Status, Chains) = (status, chains);

    /// <summary>Gets the status of the whole run. The sampler reports a final status only after its workers stop.</summary>
    public SamplingStatus Status { get; }
    /// <summary>Gets the last counts in chain index order, including chains still waiting to start.</summary>
    public ImmutableArray<ChainProgress> Chains { get; }
}
