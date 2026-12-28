// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One value and the retained transition that selected its state.</summary>
public readonly record struct SamplingTraceRow
{
    internal SamplingTraceRow(int chain, int draw, double value, in NutsDrawDiagnostics record)
    {
        Chain = chain;
        Draw = draw;
        Value = value;
        LogDensity = record.LogDensity;
        Energy = record.Energy;
        Depth = record.Depth;
        LeapfrogSteps = record.LeapfrogSteps;
        Termination = record.Termination;
        Diverged = record.Termination == NutsTermination.Divergence;
    }

    internal SamplingTraceRow(int chain, int draw, double value, in ImportedDrawDiagnostics record)
    {
        Chain = chain;
        Draw = draw;
        Value = value;
        LogDensity = record.LogDensity;
        Depth = record.Depth;
        LeapfrogSteps = record.LeapfrogSteps;
        Diverged = record.Diverged;
    }

    /// <summary>Gets the zero-based chain index.</summary>
    public int Chain { get; }
    /// <summary>Gets the zero-based index within the chain, excluding warm-up.</summary>
    public int Draw { get; }
    /// <summary>Gets the selected quantity at this draw.</summary>
    public double Value { get; }
    /// <summary>Gets the log density of the retained state, up to a constant.</summary>
    public double LogDensity { get; }
    /// <summary>Gets the energy at the retained state, or null when the file omitted it.</summary>
    public double? Energy { get; }
    /// <summary>Gets the recorded tree depth.</summary>
    public int Depth { get; }
    /// <summary>Gets the number of leapfrog steps in this transition.</summary>
    public int LeapfrogSteps { get; }
    /// <summary>Gets the reason the trajectory stopped, or null when the file omitted it.</summary>
    public NutsTermination? Termination { get; }
    /// <summary>Gets whether this trajectory diverged. NetMC records this even without a termination reason.</summary>
    public bool Diverged { get; }
}
