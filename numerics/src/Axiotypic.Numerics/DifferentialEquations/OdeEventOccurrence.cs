// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.DifferentialEquations;

/// <summary>A located event and a snapshot of its state.</summary>
public sealed class OdeEventOccurrence
{
    private readonly double[] _state;

    internal OdeEventOccurrence(int eventIndex, double time, ReadOnlySpan<double> state)
    {
        EventIndex = eventIndex;
        Time = time;
        _state = state.ToArray();
    }

    /// <summary>Zero-based index in the supplied events.</summary>
    public int EventIndex { get; }

    /// <summary>Time at which the event was located.</summary>
    public double Time { get; }

    /// <summary>Interpolated state at the event.</summary>
    public ReadOnlySpan<double> State => _state;
}
