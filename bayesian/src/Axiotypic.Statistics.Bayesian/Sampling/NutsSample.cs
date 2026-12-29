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
    /// <exception cref="InvalidOperationException">The sampler target was not a compiled model.</exception>
    /// <example>
    /// For a beta parameter, each sampled coordinate is a log odds value. Converting the
    /// sample gives probabilities in the same chain and draw order.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    /// using Axiotypic.Statistics.Bayesian.Sampling;
    ///
    /// var model = new Model();
    /// model.Parameter("p", new Beta(2, 2));
    /// var sample = NutsSampler.Sample(model.Compile(), new NutsOptions(42));
    /// double logOdds = sample.Chains[0].Positions[0, 0];
    /// var fit = sample.ToPosterior();
    /// double probability = fit["p"].Draws()[0];
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.Sampling
    ///
    /// let model = Model()
    /// model.Parameter("p", Beta(2., 2.)) |&gt; ignore
    /// let sample = NutsSampler.Sample(model.Compile(), NutsOptions 42UL)
    /// let logOdds = sample.Chains[0].Positions[System.ReadOnlySpan [| 0n; 0n |]]
    /// let fit = sample.ToPosterior()
    /// let probability = fit["p"].Draws()[0]
    /// </code>
    /// </example>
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
