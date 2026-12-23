// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.DifferentialEquations;

/// <summary>Writes every component of dy/dt at the supplied time and state.</summary>
public delegate void OdeFunction(double time, ReadOnlySpan<double> state, Span<double> derivative);

/// <summary>A continuous scalar function whose zeros are events along the solution.</summary>
public delegate double OdeEventFunction(double time, ReadOnlySpan<double> state);

/// <summary>Explicit methods for non-stiff ordinary differential equations.</summary>
public enum OdeMethod
{
    /// <summary>First-order forward Euler, fixed step.</summary>
    Euler,
    /// <summary>Second-order explicit midpoint, fixed step.</summary>
    Midpoint,
    /// <summary>Classical fourth-order Runge–Kutta, fixed step.</summary>
    RK4,
    /// <summary>Adaptive Bogacki–Shampine pair of orders three and two.</summary>
    RK23,
    /// <summary>Adaptive Dormand–Prince pair of orders five and four.</summary>
    RK45,
}

/// <summary>Crossing direction in the order the solver visits the endpoints.</summary>
public enum OdeEventDirection
{
    /// <summary>Detect either direction.</summary>
    Any,
    /// <summary>Detect a change from negative to positive.</summary>
    Rising,
    /// <summary>Detect a change from positive to negative.</summary>
    Falling,
}

/// <summary>Detect a zero of a continuous function, optionally stopping integration there.</summary>
/// <remarks>
/// Each accepted step brackets at most one root per function. Reduce MaxStep to separate crossings. An undirected event
/// that is zero at the initial time occurs there. A directed one takes its direction from the sign at the end of the
/// first accepted step.
/// </remarks>
public sealed record OdeEvent(OdeEventFunction Function, OdeEventDirection Direction = OdeEventDirection.Any,
    bool IsTerminal = false);

/// <summary>Controls step selection, work limits and the information retained by an ODE solve.</summary>
public sealed record OdeOptions
{
    /// <summary>The integration method. Defaults to adaptive RK45.</summary>
    public OdeMethod Method { get; init; } = OdeMethod.RK45;

    /// <summary>Positive step magnitude. Zero selects an automatic first step or uses MaxStep for fixed methods.</summary>
    public double InitialStep { get; init; }

    /// <summary>Smallest permitted step magnitude, except for the last step to the target.</summary>
    public double MinStep { get; init; }

    /// <summary>Upper bound on step magnitude in either direction.</summary>
    public double MaxStep { get; init; } = double.PositiveInfinity;

    /// <summary>Relative tolerance for the local error estimate of adaptive methods.</summary>
    public double RelativeTolerance { get; init; } = 1e-6;

    /// <summary>Absolute tolerance in state units for adaptive methods.</summary>
    public double AbsoluteTolerance { get; init; } = 1e-9;

    /// <summary>Optional per-component absolute tolerances replacing AbsoluteTolerance.</summary>
    public ReadOnlyMemory<double> AbsoluteTolerances { get; init; }

    /// <summary>Maximum total step attempts, including rejections.</summary>
    public int MaxSteps { get; init; } = 100_000;

    /// <summary>Maximum derivative calls including initialization and rejected steps.</summary>
    public int MaxEvaluations { get; init; } = 1_000_000;

    /// <summary>Retain interpolation data for queries inside the integrated interval. Defaults to true.</summary>
    /// <remarks>This keeps about 48 bytes per component for each accepted step.</remarks>
    public bool DenseOutput { get; init; } = true;

    /// <summary>Optional event functions, indexed in declaration order.</summary>
    public IReadOnlyList<OdeEvent> Events { get; init; } = [];
}
