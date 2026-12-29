// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>Tracks the latest counts for one call to <c>NutsSampler.SampleRecorded</c>.</summary>
/// <remarks>
/// Create a fresh monitor for each fit. It keeps no draws, starting values or history. Only the sampling call
/// returns the outcome. If a queue skips the call, the monitor stays in <see cref="SamplingStatus.Waiting"/>.
/// </remarks>
public sealed class SamplingProgress
{
    /// <summary>Starts with one waiting entry per chain. Use the chain count from the sampling options.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="chains"/> is less than one.</exception>
    public SamplingProgress(int chains) => Monitor = new NutsProgress(chains, countsOnly: true);

    internal NutsProgress Monitor { get; }

    /// <summary>Copies the latest counts. Call from any thread, even after failure or cancellation.</summary>
    /// <remarks>
    /// Chains publish at phase changes and in batches. A reader can skip updates. Counts can lag a stop.
    /// </remarks>
    public SamplingSnapshot Read()
    {
        // Read status first so a final status includes every worker's last publication.
        var status = Monitor.Status;
        var chains = ImmutableArray.CreateBuilder<ChainProgress>(Monitor.ChainCount);
        for (var i = 0; i < Monitor.ChainCount; i++)
        {
            var latest = Monitor[i].Latest;
            chains.Add(new ChainProgress(latest.Phase, latest.Warmup, latest.Retained));
        }

        return new SamplingSnapshot(status, chains.MoveToImmutable());
    }
}
