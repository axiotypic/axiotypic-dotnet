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
