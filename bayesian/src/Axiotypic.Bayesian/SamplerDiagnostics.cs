// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

/// <summary>The settings of a NUTS run and one diagnostic record for each retained transition.</summary>
/// <remarks>
/// These describe the original draws. After an update or a resampling step the rows are different, so do not match
/// these records with the new rows.
/// </remarks>
public sealed class SamplerDiagnostics
{
    private readonly ReadOnlyMemory<NutsDrawDiagnostics>[] _chains;

    internal SamplerDiagnostics(NutsOptions options, ReadOnlyMemory<NutsDrawDiagnostics>[] chains) =>
        (Options, _chains) = (options, chains);

    /// <summary>Gets the sampling settings.</summary>
    public NutsOptions Options { get; }

    /// <summary>Gets the diagnostics of retained transitions in one chain.</summary>
    public ReadOnlySpan<NutsDrawDiagnostics> Statistics(int chain) => _chains[chain].Span;

    /// <summary>Gets the number of divergent retained transitions, excluding warm-up.</summary>
    public int Divergences => Count(NutsTermination.Divergence);

    /// <summary>Gets the number of retained transitions stopped by the depth limit.</summary>
    public int MaximumDepthHits => Count(NutsTermination.MaximumDepth);

    /// <summary>Gets the energy-based fraction of missing information (E-BFMI) of one chain, excluding warm-up.</summary>
    /// <remarks>
    /// This is the sum of squared changes in energy between consecutive draws, divided by the sum of squared distances
    /// from the mean energy. A low value means that the chain reaches the edges of the posterior slowly. ArviZ gives a
    /// rule of thumb that a value below 0.3 points to poor sampling. The result is NaN for a chain with one draw, or
    /// with the same energy at every draw. See Betancourt (2016), https://arxiv.org/abs/1604.00695.
    /// </remarks>
    public double Ebfmi(int chain)
    {
        var records = Statistics(chain);
        var energies = new double[records.Length];
        var maximum = 0.0;
        for (var i = 0; i < energies.Length; i++)
        {
            energies[i] = records[i].Energy;
            maximum = Math.Max(maximum, Math.Abs(energies[i]));
        }

        // Scale by an exact power of two, so that no square overflows or rounds to zero. Subtract the first energy, so
        // that the spread of equal energies is exactly zero.
        var shift = maximum == 0 ? 0 : -Math.ILogB(maximum);
        var first = Math.ScaleB(energies[0], shift);
        var sum = 0.0;
        for (var i = 0; i < energies.Length; i++)
        {
            energies[i] = Math.ScaleB(energies[i], shift) - first;
            sum += energies[i];
        }

        var mean = sum / energies.Length;
        var changes = 0.0;
        var spread = 0.0;
        for (var i = 0; i < energies.Length; i++)
        {
            var change = energies[i] - energies[Math.Max(i - 1, 0)];
            var distance = energies[i] - mean;
            changes += change * change;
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
