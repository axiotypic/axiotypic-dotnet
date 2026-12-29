// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>A trajectory endpoint with a consistent cached log density, gradient and energy.</summary>
/// <remarks>Views are borrowed until the next step. Use <see cref="Copy()"/> to retain an independent endpoint.</remarks>
public sealed class LeapfrogState
{
    // The two buffers hold position, momentum and gradient in consecutive blocks. Only a fully
    // validated endpoint becomes current, so a failed evaluation cannot damage a trajectory.
    private double[] _current;
    private double[] _trial;

    internal LeapfrogState(LeapfrogIntegrator integrator)
    {
        Integrator = integrator;
        _current = new double[checked(3 * integrator.CoordinateCount)];
        _trial = new double[_current.Length];
    }

    internal LeapfrogIntegrator Integrator { get; }
    internal Span<double> TrialPosition => _trial.AsSpan(0, Integrator.CoordinateCount);
    internal Span<double> TrialMomentum => _trial.AsSpan(Integrator.CoordinateCount, Integrator.CoordinateCount);
    internal Span<double> TrialGradient => _trial.AsSpan(2 * Integrator.CoordinateCount);

    /// <summary>Gets the unconstrained position.</summary>
    public ReadOnlySpan<double> Position => _current.AsSpan(0, Integrator.CoordinateCount);
    /// <summary>Gets the conjugate momentum.</summary>
    public ReadOnlySpan<double> Momentum => _current.AsSpan(Integrator.CoordinateCount, Integrator.CoordinateCount);
    /// <summary>Gets the derivative of the log density at the current position.</summary>
    public ReadOnlySpan<double> Gradient => _current.AsSpan(2 * Integrator.CoordinateCount);
    /// <summary>Gets the current log density.</summary>
    public double LogDensity { get; private set; }
    /// <summary>Gets one half of the inverse-mass-weighted squared momentum.</summary>
    public double KineticEnergy { get; private set; }
    /// <summary>Gets kinetic energy minus log density.</summary>
    public double Hamiltonian { get; private set; }

    // Retain the exact remainder at each endpoint. Subtracting only the rounded Hamiltonians loses
    // small steps at a large offset. Subtracting the components first can instead lose a small endpoint.
    internal (double Total, double Remainder) Energy => (Hamiltonian,
        FloatingPointSummation<double>.RoundingError(KineticEnergy, -LogDensity, Hamiltonian));

    internal double EnergyChange((double Total, double Remainder) start) =>
        (Hamiltonian - start.Total) + (Energy.Remainder - start.Remainder);

    /// <summary>Copies the current state for an independent trajectory without reevaluating the target.</summary>
    public LeapfrogState Copy()
    {
        var copy = new LeapfrogState(Integrator);
        CopyTo(copy);
        return copy;
    }

    internal void CopyTo(LeapfrogState destination)
    {
        System.Diagnostics.Debug.Assert(Integrator == destination.Integrator && this != destination);
        _current.CopyTo(destination._trial, 0);
        destination.Commit(LogDensity, KineticEnergy, Hamiltonian);
    }

    /// <summary>Starts an independent trajectory with new momentum and the cached target evaluation.</summary>
    /// <remarks>Copies the momentum and recomputes kinetic and total energy using the same inverse mass.</remarks>
    public LeapfrogState Copy(ReadOnlySpan<double> momentum) => Integrator.WithMomentum(this, momentum);

    internal void Commit(double logDensity, double kineticEnergy, double hamiltonian)
    {
        (_current, _trial) = (_trial, _current);
        LogDensity = logDensity;
        KineticEnergy = kineticEnergy;
        Hamiltonian = hamiltonian;
    }
}
