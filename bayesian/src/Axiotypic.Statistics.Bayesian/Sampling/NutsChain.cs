// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>Retained unconstrained positions, transition diagnostics and final tuning for a chain.</summary>
/// <remarks>
/// The second index of <see cref="Positions"/> selects a sampler coordinate. For example,
/// a positive parameter with a log transform appears here as its logarithm. When the
/// target is a compiled model, use <see cref="NutsSample.ToPosterior"/> on the sample
/// to recover named values on their declared scales.
/// </remarks>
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
        Correction = warm.Trajectory.Integrator.Correction;
        _inverseMass = warm.Trajectory.Integrator.InverseMass.ToArray();
        StepSize = warm.Trajectory.StepSize;
        MassUpdates = warm.MassUpdates;
        WarmupDivergences = warm.Divergences;
        WarmupMaximumDepthHits = warm.MaximumDepthHits;
        WarmupMeanAcceptance = warm.MeanAcceptance;
    }

    internal LowRankMetric? Correction { get; }
    internal ReadOnlyMemory<NutsDrawDiagnostics> RetainedDiagnostics => _diagnostics;
    internal ReadOnlySpan<double> Values => _values;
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
