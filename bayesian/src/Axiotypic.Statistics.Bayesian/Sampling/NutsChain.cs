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
    private readonly NutsDrawDiagnostics[] _diagnostics;

    // A recorded run passes its record, so that the inverse mass exists only once.
    internal NutsChain(int index, double[] values, NutsDrawDiagnostics[] diagnostics, NutsWarmupResult warm,
        WarmupRecord? record = null)
    {
        Index = index;
        _values = values;
        _diagnostics = diagnostics;
        Correction = warm.Trajectory.Integrator.Correction;
        Warmup = record ?? warm.ToRecord();
    }

    private int CoordinateCount => Warmup.InverseMass.Length;

    internal LowRankMetric? Correction { get; }
    internal WarmupRecord Warmup { get; }
    internal ReadOnlyMemory<NutsDrawDiagnostics> RetainedDiagnostics => _diagnostics;
    internal ReadOnlySpan<double> Values => _values;
    internal ReadOnlySpan<double> Position(int draw) => _values.AsSpan(draw * CoordinateCount, CoordinateCount);

    /// <summary>Gets the zero-based chain and random stream index.</summary>
    public int Index { get; }
    /// <summary>Gets a zero-copy view indexed by [draw, unconstrained coordinate].</summary>
    public ReadOnlyTensorSpan<double> Positions => new(_values, [_diagnostics.Length, CoordinateCount]);
    /// <summary>Gets one diagnostic record per retained transition.</summary>
    public ReadOnlySpan<NutsDrawDiagnostics> Diagnostics => _diagnostics;
    /// <summary>Gets the frozen step size used for all retained transitions.</summary>
    public double StepSize => Warmup.StepSize;
    /// <summary>Gets the frozen diagonal inverse mass.</summary>
    public ReadOnlySpan<double> InverseMass => Warmup.InverseMass.AsSpan();
    /// <summary>Gets the number of mass updates during warm-up.</summary>
    public int MassUpdates => Warmup.MassUpdates;
    /// <summary>Gets the number of divergences during warm-up alone.</summary>
    public int WarmupDivergences => Warmup.Divergences;
    /// <summary>Gets the number of depth-limit terminations during warm-up alone.</summary>
    public int WarmupMaximumDepthHits => Warmup.MaximumDepthHits;
    /// <summary>Gets the mean of the warm-up transition acceptance statistics.</summary>
    public double WarmupMeanAcceptance => Warmup.MeanAcceptance;
}
