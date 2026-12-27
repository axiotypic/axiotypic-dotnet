// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian.Sampling;

/// <summary>Reversible leapfrog steps for a separable Hamiltonian with constant diagonal inverse mass.</summary>
/// <remarks>
/// See Radford M. Neal, MCMC Using Hamiltonian Dynamics, equations (2.28)–(2.30),
/// https://arxiv.org/abs/1206.1901. The target returns the gradient of log density, so a momentum
/// update adds the gradient. A state belongs to one integrator and one trajectory at a time.
/// </remarks>
public sealed class LeapfrogIntegrator
{
    private readonly ILogDensity _target;
    private readonly double[] _inverseMass;

    /// <summary>Uses unit mass for every unconstrained coordinate.</summary>
    public LeapfrogIntegrator(ILogDensity target)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(target.CoordinateCount, nameof(target));
        _target = target;
        _inverseMass = new double[target.CoordinateCount];
        Array.Fill(_inverseMass, 1.0);
    }

    /// <summary>Copies one finite, positive inverse mass per unconstrained coordinate.</summary>
    public LeapfrogIntegrator(ILogDensity target, ReadOnlySpan<double> inverseMass)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(target.CoordinateCount, nameof(target));
        if (inverseMass.Length != target.CoordinateCount)
        {
            throw new ArgumentException("Supply one inverse mass per coordinate.", nameof(inverseMass));
        }

        _target = target;
        _inverseMass = inverseMass.ToArray();
        if (Array.Exists(_inverseMass, x => !double.IsFinite(x) || x <= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(inverseMass), "Inverse masses must be finite and positive.");
        }
    }

    /// <summary>Gets the number of unconstrained coordinates.</summary>
    public int CoordinateCount => _inverseMass.Length;

    /// <summary>Gets the diagonal of the inverse mass matrix.</summary>
    public ReadOnlySpan<double> InverseMass => _inverseMass;

    internal LeapfrogIntegrator WithInverseMass(ReadOnlySpan<double> values) => new(_target, values);

    /// <summary>Copies the initial coordinates, evaluates the target once and caches the gradient.</summary>
    public LeapfrogState CreateState(ReadOnlySpan<double> position, ReadOnlySpan<double> momentum)
    {
        if (position.Length != CoordinateCount || !VectorKernels.AllFinite(position))
        {
            throw new ArgumentException("Supply a finite position for each coordinate.", nameof(position));
        }

        ValidateMomentum(momentum);

        var state = new LeapfrogState(this);
        if (!TryStart(state, position, momentum, out var rejection))
        {
            throw new ArgumentException(rejection.Process?.FailureMessage
                ?? "The initial log density, gradient and Hamiltonian must all be finite.");
        }

        return state;
    }

    // The caller has checked both vectors. The rejection has a meaning only when this returns false.
    internal bool TryStart(LeapfrogState state, ReadOnlySpan<double> position, ReadOnlySpan<double> momentum,
        out Rejection rejection)
    {
        position.CopyTo(state.TrialPosition);
        momentum.CopyTo(state.TrialMomentum);
        double logDensity;
        if (_target is IDiagnosedLogDensity diagnosed)
        {
            logDensity = diagnosed.Evaluate(state.TrialPosition, state.TrialGradient, out rejection);
        }
        else
        {
            logDensity = EvaluateTrial(state);
            rejection = new Rejection(double.IsFinite(logDensity), Process: null);
        }

        return CommitIfFinite(state, logDensity);
    }

    internal LeapfrogState WithMomentum(LeapfrogState source, ReadOnlySpan<double> momentum)
    {
        ValidateMomentum(momentum);
        var copy = new LeapfrogState(this);
        source.Position.CopyTo(copy.TrialPosition);
        source.Gradient.CopyTo(copy.TrialGradient);
        momentum.CopyTo(copy.TrialMomentum);
        if (!CommitIfFinite(copy, source.LogDensity))
        {
            throw new ArgumentException("The new momentum must give a finite Hamiltonian.", nameof(momentum));
        }

        return copy;
    }

    private void ValidateMomentum(ReadOnlySpan<double> momentum)
    {
        if (momentum.Length != CoordinateCount || !VectorKernels.AllFinite(momentum))
        {
            throw new ArgumentException("Supply a finite momentum for each coordinate.", nameof(momentum));
        }
    }

    /// <summary>Attempts one signed step, reusing the initial gradient and evaluating the endpoint once.</summary>
    /// <returns>False for a non-finite proposal. The state then retains its entire previous value.</returns>
    /// <remarks>
    /// Within a sampling trajectory, treat failure as a divergence and stop. Retry with a different
    /// step size only outside that trajectory, for example during a warmup step-size search.
    /// </remarks>
    public bool TryStep(LeapfrogState state, double stepSize)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Integrator != this)
        {
            throw new ArgumentException("The state belongs to another integrator.", nameof(state));
        }

        var half = 0.5 * stepSize;
        if (half == 0 || !double.IsFinite(stepSize))
        {
            throw new ArgumentOutOfRangeException(nameof(stepSize));
        }

        // p = p + (h / 2) g and q = q + h W p, then the second half of the momentum after the new gradient.
        // proofs/Axiotypic/Bayesian/Leapfrog.lean proves that this is reversible and preserves volume, apart from
        // rounding. Change its model with this code.
        var q = state.TrialPosition;
        var p = state.TrialMomentum;
        state.Momentum.CopyTo(p);
        VectorKernels.AccumulateProduct(p, state.Gradient, new ReadOnlySpan<double>(in half));
        VectorKernels.Multiply(_inverseMass, p, q);
        VectorKernels.Multiply(q, new ReadOnlySpan<double>(in stepSize), q);
        VectorKernels.Add(state.Position, q, q);
        if (!VectorKernels.AllFinite(q) || !VectorKernels.AllFinite(p))
        {
            return false;
        }

        var logDensity = EvaluateTrial(state);
        VectorKernels.AccumulateProduct(p, state.TrialGradient, new ReadOnlySpan<double>(in half));
        return CommitIfFinite(state, logDensity);
    }

    private double EvaluateTrial(LeapfrogState state)
    {
        // A target that leaves a coordinate unwritten must never inherit a derivative from an earlier step.
        state.TrialGradient.Fill(double.NaN);
        return _target.Evaluate(state.TrialPosition, state.TrialGradient);
    }

    private bool CommitIfFinite(LeapfrogState state, double logDensity)
    {
        if (!double.IsFinite(logDensity) || !VectorKernels.AllFinite(state.TrialGradient))
        {
            return false;
        }

        var kinetic = 0.0;
        ReadOnlySpan<double> inverseMass = _inverseMass;
        var momentum = state.TrialMomentum[..inverseMass.Length];
        for (var i = 0; i < inverseMass.Length; i++)
        {
            var p = momentum[i];
            kinetic += (0.5 * p) * (inverseMass[i] * p);
        }

        var energy = kinetic - logDensity;
        if (!double.IsFinite(energy))
        {
            return false;
        }

        state.Commit(logDensity, kinetic, energy);
        return true;
    }
}

// Why a target has no usable value at a position. A compiled model reports negative infinity and NaN for both causes,
// so it says separately whether the density was finite and which Gaussian process failed, if one did.
internal readonly record struct Rejection(bool FiniteDensity, GaussianProcessNode? Process);

// A target that can say why it has no usable value. The rejection has a meaning only when the result is not finite.
internal interface IDiagnosedLogDensity : ILogDensity
{
    double Evaluate(ReadOnlySpan<double> position, Span<double> gradient, out Rejection rejection);
}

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
