// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>Independent chains in stream order with the settings used to generate them.</summary>
public sealed class NutsSample
{
    private readonly CompiledModel? _model;

    internal NutsSample(NutsOptions options, int coordinateCount, NutsChain[] chains, CompiledModel? model)
        => (Options, CoordinateCount, Chains, _model) = (options, coordinateCount, Array.AsReadOnly(chains), model);

    /// <summary>Projects the existing draws of a compiled model onto its named variables without resampling.</summary>
    public Posterior ToPosterior(CancellationToken cancellationToken = default)
    {
        if (_model is null)
        {
            throw new InvalidOperationException("Named posterior draws require a compiled model.");
        }

        return Posterior.From(this, _model, cancellationToken);
    }

    /// <summary>Gets the run settings, including the seed.</summary>
    public NutsOptions Options { get; }
    /// <summary>Gets the private initialization and tuning record when capture was requested.</summary>
    public SamplingRecord? Record { get; internal set; }
    /// <summary>Gets the number of unconstrained coordinates.</summary>
    public int CoordinateCount { get; }
    /// <summary>Gets the chains in increasing index order.</summary>
    public IReadOnlyList<NutsChain> Chains { get; }

    /// <summary>Copies all positions to [chain, draw, unconstrained coordinate] in logical order.</summary>
    public void CopyDrawsTo(TensorSpan<double> destination)
    {
        VariableDraws.ValidateDestination(destination, [Chains.Count, Options.Draws, CoordinateCount]);
        foreach (var chain in Chains)
        {
            VariableDraws.CopyChain(chain.Values, chain.Index, destination);
        }
    }
}
