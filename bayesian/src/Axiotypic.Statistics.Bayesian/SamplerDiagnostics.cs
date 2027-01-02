// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The settings of a NUTS run, what its warm-up learned and one diagnostic record for each retained transition.</summary>
/// <remarks>
/// These describe the original draws. After an update or a resampling step the rows are different, so do not match
/// these records with the new rows.
/// </remarks>
public sealed class SamplerDiagnostics
{
    private readonly ReadOnlyMemory<NutsDrawDiagnostics>[] _chains;
    private readonly WarmupRecord?[] _warmup;

    internal SamplerDiagnostics(NutsOptions options, ReadOnlyMemory<NutsDrawDiagnostics>[] chains, WarmupRecord[]? warmup = null) =>
        (Options, _chains, _warmup) = (options, chains, warmup ?? new WarmupRecord?[chains.Length]);

    /// <summary>Gets the sampling settings.</summary>
    /// <remarks>Saved draws omit the worker limit. After a reload, <see cref="NutsOptions.MaxDegreeOfParallelism"/> is −1.</remarks>
    public NutsOptions Options { get; }

    internal SamplingRecord? Record { get; init; }

    /// <summary>Gets the diagnostics of retained transitions in one chain.</summary>
    /// <param name="chain">The zero-based chain.</param>
    /// <exception cref="ArgumentOutOfRangeException">There is no such chain.</exception>
    public ReadOnlySpan<NutsDrawDiagnostics> Statistics(int chain)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(chain);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(chain, _chains.Length);
        return _chains[chain].Span;
    }

    /// <summary>Gets what one chain learned in warm-up: its step size and scales, and totals over its discarded transitions.</summary>
    /// <param name="chain">The zero-based chain.</param>
    /// <returns>The results, or null if the draws come from a file that lacks them. Null does not mean that warm-up went well.</returns>
    /// <remarks>
    /// Package versions up to 0.27.0 wrote files without these results. <see cref="WarmupRecord.InverseMass"/> has the
    /// square of the scale of each coordinate, in the order of <see cref="ModelParameter.Offset"/>. After an update it
    /// covers only the parameters of the original fit.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">There is no such chain.</exception>
    public WarmupRecord? Warmup(int chain)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(chain);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(chain, _chains.Length);
        return _warmup[chain];
    }

    /// <summary>Gets the number of divergent retained transitions, excluding warm-up.</summary>
    public int Divergences => Count(NutsTermination.Divergence);

    /// <summary>Gets the number of retained transitions stopped by the depth limit.</summary>
    public int MaximumDepthHits => Count(NutsTermination.MaximumDepth);

    /// <summary>Gets the energy-based fraction of missing information (E-BFMI) of one chain, excluding warm-up.</summary>
    /// <remarks>
    /// This is the sum of squared changes in energy between consecutive draws, divided by the sum of squared distances
    /// from the mean energy. A low value suggests that the chain moves slowly between energy levels. ArviZ gives a
    /// rule of thumb that a value below 0.3 points to poor sampling. The result is NaN for a chain with one draw, or
    /// with the same energy at every draw. See Betancourt (2016), https://arxiv.org/abs/1604.00695.
    /// </remarks>
    /// <param name="chain">The zero-based chain.</param>
    /// <exception cref="ArgumentOutOfRangeException">There is no such chain.</exception>
    public double Ebfmi(int chain)
    {
        var records = Statistics(chain);
        var maximum = 0.0;
        foreach (ref readonly var record in records)
        {
            maximum = Math.Max(maximum, Math.Abs(record.Energy));
        }

        if (maximum == 0)
        {
            return double.NaN;
        }

        // Even the smallest subnormal can be squared after scaling by 2^1023. Subtract the first
        // energy so that the spread of equal energies is exactly zero.
        var scale = Math.ScaleB(1, Math.Min(1023, -Math.ILogB(maximum)));
        var first = records[0].Energy * scale;
        var sum = 0.0;
        var changes = 0.0;
        var previous = 0.0;
        for (var i = 1; i < records.Length; i++)
        {
            var current = records[i].Energy * scale - first;
            var change = current - previous;
            changes += change * change;
            sum += current;
            previous = current;
        }

        var mean = sum / records.Length;
        var spread = 0.0;
        foreach (ref readonly var record in records)
        {
            var distance = record.Energy * scale - first - mean;
            spread += distance * distance;
        }

        return changes / spread;
    }

    private int Count(NutsTermination reason)
    {
        var count = 0;
        foreach (var chain in _chains)
        {
            foreach (var diagnostic in chain.Span)
            {
                if (diagnostic.Termination == reason)
                {
                    count++;
                }
            }
        }

        return count;
    }
}
