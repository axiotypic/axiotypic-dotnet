// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.DifferentialEquations;

/// <summary>Controls step selection, work limits and the information retained by an ODE solve.</summary>
public sealed record OdeOptions
{
    /// <summary>The integration method. Defaults to adaptive RK45.</summary>
    public OdeMethod Method { get; init; } = OdeMethod.RK45;

    /// <summary>Positive step magnitude. Zero selects an automatic first step or uses MaxStep for fixed methods.</summary>
    public double InitialStep { get; init; }

    /// <summary>Lower bound on attempted steps, except for a shorter last step to the target.</summary>
    /// <remarks>A terminal event can truncate a step. Fixed grids allow for rounding of the step times.</remarks>
    public double MinStep { get; init; }

    /// <summary>Upper bound on step magnitude in either direction, subject to fixed-grid rounding.</summary>
    public double MaxStep { get; init; } = double.PositiveInfinity;

    /// <summary>Relative tolerance for the local error estimate of adaptive methods.</summary>
    public double RelativeTolerance { get; init; } = 1e-6;

    /// <summary>Absolute tolerance in state units for adaptive methods.</summary>
    public double AbsoluteTolerance { get; init; } = 1e-9;

    /// <summary>Optional per-component absolute tolerances replacing AbsoluteTolerance.</summary>
    public ReadOnlyMemory<double> AbsoluteTolerances { get; init; }

    /// <summary>Maximum total step attempts, including rejections.</summary>
    public int MaxSteps { get; init; } = 100_000;

    /// <summary>Maximum derivative calls, including initialization and rejected steps. Event calls are separate.</summary>
    public int MaxEvaluations { get; init; } = 1_000_000;

    /// <summary>Retain interpolation data for queries inside the integrated interval. Defaults to true.</summary>
    /// <remarks>Each accepted step stores 48 bytes per component and 16 bytes for its length and endpoint time,
    /// before storage overhead. Event snapshots are retained even when dense output is off.</remarks>
    public bool DenseOutput { get; init; } = true;

    /// <summary>Optional event functions, indexed in declaration order.</summary>
    public IReadOnlyList<OdeEvent> Events { get; init; } = [];
}
