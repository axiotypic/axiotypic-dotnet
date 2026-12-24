// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Bayesian;

/// <summary>Log density and energy of a retained state, and diagnostics of the transition that selected it.</summary>
/// <remarks>
/// <c>Energy</c> is the kinetic energy minus the log density. It uses the momentum that the trajectory had at the
/// selected position, and not the momentum that started the trajectory.
/// </remarks>
public readonly record struct NutsDrawDiagnostics(double LogDensity, double Energy, NutsTermination Termination,
    int Depth, int LeapfrogSteps, double MeanAcceptance, double MaximumEnergyIncrease);

/// <summary>Retained unconstrained positions, transition diagnostics and final tuning for a chain.</summary>
public sealed class NutsChain
{
    private readonly double[] _values;
    private readonly double[] _inverseMass;
    private readonly NutsDrawDiagnostics[] _diagnostics;

    internal NutsChain(int index, double[] values, NutsDrawDiagnostics[] diagnostics, NutsWarmupResult warm)
    {
        Index = index;
        _values = values;
        _diagnostics = diagnostics;
        _inverseMass = warm.Trajectory.Integrator.InverseMass.ToArray();
        StepSize = warm.Trajectory.StepSize;
        MassUpdates = warm.MassUpdates;
        WarmupDivergences = warm.Divergences;
        WarmupMaximumDepthHits = warm.MaximumDepthHits;
        WarmupMeanAcceptance = warm.MeanAcceptance;
    }

    internal ReadOnlyMemory<NutsDrawDiagnostics> RetainedDiagnostics => _diagnostics;
    internal ReadOnlySpan<double> Position(int draw) => _values.AsSpan(draw * _inverseMass.Length, _inverseMass.Length);

    /// <summary>Gets the zero-based chain and random stream index.</summary>
    public int Index { get; }
    /// <summary>Gets a zero-copy view indexed by [draw, unconstrained coordinate].</summary>
    public ReadOnlyTensorSpan<double> Positions => new(_values, [_diagnostics.Length, _inverseMass.Length]);
    /// <summary>Gets one diagnostic record per retained transition.</summary>
    public ReadOnlySpan<NutsDrawDiagnostics> Diagnostics => _diagnostics;
    /// <summary>Gets the frozen step size used for all retained transitions.</summary>
    public double StepSize { get; }
    /// <summary>Gets the frozen diagonal inverse mass.</summary>
    public ReadOnlySpan<double> InverseMass => _inverseMass;
    /// <summary>Gets the number of mass updates during warm-up.</summary>
    public int MassUpdates { get; }
    /// <summary>Gets the number of divergences during warm-up alone.</summary>
    public int WarmupDivergences { get; }
    /// <summary>Gets the number of depth-limit terminations during warm-up alone.</summary>
    public int WarmupMaximumDepthHits { get; }
    /// <summary>Gets the mean of the warm-up transition acceptance statistics.</summary>
    public double WarmupMeanAcceptance { get; }
}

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
    /// <summary>Gets the number of unconstrained coordinates.</summary>
    public int CoordinateCount { get; }
    /// <summary>Gets the chains in increasing index order.</summary>
    public IReadOnlyList<NutsChain> Chains { get; }

    /// <summary>Copies all positions to [chain, draw, unconstrained coordinate] in logical order.</summary>
    public void CopyDrawsTo(TensorSpan<double> destination)
    {
        PosteriorVariable.ValidateDestination(destination, [Chains.Count, Options.Draws, CoordinateCount]);
        foreach (var chain in Chains)
        {
            var values = chain.Positions;
            for (var i = 0; i < Options.Draws; i++)
            {
                for (var j = 0; j < CoordinateCount; j++)
                {
                    destination[chain.Index, i, j] = values[i, j];
                }
            }
        }
    }
}
