// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>Reversible leapfrog steps for a separable Hamiltonian with constant diagonal inverse mass.</summary>
/// <remarks>
/// A step changes momentum for half a step, position for a full step, then momentum for another half.
/// The gradient of the log density controls the momentum changes. The Hamiltonian is the sum of kinetic
/// energy and negative log density. Exact motion would keep this sum constant. A large increase during
/// numerical integration can signal a step size that is too large.
/// <para>
/// Follows <see href="https://doi.org/10.1201/b10905-6">Neal (2011)</see>, equations 2.28 to 2.30 in the
/// <see href="https://arxiv.org/abs/1206.1901">arXiv version</see>. The target returns the gradient of log density, so
/// a momentum update adds the gradient. A state belongs to one integrator and one trajectory at a time.
/// </para>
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

    internal LowRankMetric? Correction { get; private init; }

    internal LeapfrogIntegrator WithInverseMass(ReadOnlySpan<double> values, LowRankMetric? correction = null)
    {
        var result = new LeapfrogIntegrator(_target, values) { Correction = correction };
        correction?.CopyDiagonal(result._inverseMass);
        return result;
    }

    internal void Velocity(ReadOnlySpan<double> momentum, Span<double> result)
    {
        if (Correction is { } metric)
        {
            metric.Velocity(momentum, result);
        }
        else
        {
            VectorKernels.Multiply(_inverseMass, momentum, result);
        }
    }

    internal void ScaleMomentum(Span<double> normal)
    {
        if (Correction is { } metric)
        {
            metric.Momentum(normal);
            return;
        }

        for (var i = 0; i < normal.Length; i++)
        {
            normal[i] /= Math.Sqrt(_inverseMass[i]);
        }
    }

    /// <summary>Copies the initial coordinates, evaluates the target once and caches the gradient.</summary>
    public LeapfrogState CreateState(ReadOnlySpan<double> position, ReadOnlySpan<double> momentum)
        => CreateState(position, momentum, null);

    internal LeapfrogState CreateState(ReadOnlySpan<double> position, ReadOnlySpan<double> momentum,
        LeapfrogState? destination)
    {
        // A state from another mass can have the same length, and would then pair this energy with that mass.
        System.Diagnostics.Debug.Assert(destination is null || destination.Integrator == this);
        if (position.Length != CoordinateCount || !Numerics.VectorKernels.AllFinite(position))
        {
            throw new ArgumentException("Supply a finite position for each coordinate.", nameof(position));
        }

        ValidateMomentum(momentum);

        var state = destination ?? new LeapfrogState(this);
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

    internal LeapfrogState WithMomentum(LeapfrogState source, ReadOnlySpan<double> momentum,
        LeapfrogState? destination = null)
    {
        ValidateMomentum(momentum);
        var copy = destination ?? new LeapfrogState(this);
        source.Position.CopyTo(copy.TrialPosition);
        source.Gradient.CopyTo(copy.TrialGradient);
        momentum.CopyTo(copy.TrialMomentum);
        if (!CommitIfFinite(copy, source.LogDensity))
        {
            throw new ArgumentException("The new momentum must give a finite Hamiltonian.", nameof(momentum));
        }

        return copy;
    }

    // The same position at rest, for an integrator that changes only the mass. The mass affects only the kinetic energy,
    // so the density and gradient of the source still hold. The source keeps its owner and its buffers.
    internal LeapfrogState Adopt(LeapfrogState source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!ReferenceEquals(source.Integrator._target, _target))
        {
            throw new ArgumentException("The state belongs to another target.", nameof(source));
        }

        // A new state starts with zero momentum.
        var state = new LeapfrogState(this);
        return WithMomentum(source, state.TrialMomentum, state);
    }

    private void ValidateMomentum(ReadOnlySpan<double> momentum)
    {
        if (momentum.Length != CoordinateCount || !Numerics.VectorKernels.AllFinite(momentum))
        {
            throw new ArgumentException("Supply a finite momentum for each coordinate.", nameof(momentum));
        }
    }

    /// <summary>Attempts one signed step, reusing the initial gradient and evaluating the endpoint once.</summary>
    /// <returns>False for a non-finite proposal. The state then retains its entire previous value.</returns>
    /// <remarks>
    /// Within a sampling trajectory, treat failure as a divergence and stop. Retry with a different
    /// step size only outside that trajectory, for example during a search for the step size in warm-up.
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
        // rounding, for the public diagonal integrator. The internal fixed low-rank trial uses the same
        // kick and drift with a different linear map. Its reversibility is checked against a dense reference.
        var q = state.TrialPosition;
        var p = state.TrialMomentum;
        state.Momentum.CopyTo(p);
        VectorKernels.AccumulateProduct(p, state.Gradient, new ReadOnlySpan<double>(in half));
        Velocity(p, q);
        VectorKernels.Multiply(q, new ReadOnlySpan<double>(in stepSize), q);
        VectorKernels.Add(state.Position, q, q);
        if (!Numerics.VectorKernels.AllFinite(p))
        {
            return false;
        }

        if (!Numerics.VectorKernels.AllFinite(q))
        {
            // W p can overflow even when W (h p) fits. Use the full metric again, including any rotation.
            // EvaluateTrial overwrites this scratch space before the target sees it.
            var drift = state.TrialGradient;
            VectorKernels.Multiply(p, new ReadOnlySpan<double>(in stepSize), drift);
            Velocity(drift, drift);
            for (var i = 0; i < q.Length; i++)
            {
                if (!double.IsFinite(q[i]))
                {
                    q[i] = state.Position[i] + drift[i];
                    if (!double.IsFinite(q[i]))
                    {
                        return false;
                    }
                }
            }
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

    internal double Kinetic(ReadOnlySpan<double> momentum)
    {
        if (Correction is { } metric)
        {
            return metric.Kinetic(momentum);
        }

        var kinetic = 0.0;
        ReadOnlySpan<double> inverseMass = _inverseMass;
        momentum = momentum[..inverseMass.Length];
        for (var i = 0; i < inverseMass.Length; i++)
        {
            var p = momentum[i];
            // Halve the velocity only if it would overflow. Halving it unconditionally can lose subnormal terms.
            var velocity = inverseMass[i] * p;
            kinetic += double.IsInfinity(velocity) ? p * (inverseMass[i] * (0.5 * p)) : (0.5 * p) * velocity;
        }

        return kinetic;
    }

    private bool CommitIfFinite(LeapfrogState state, double logDensity)
    {
        if (!double.IsFinite(logDensity) || !Numerics.VectorKernels.AllFinite(state.TrialGradient))
        {
            return false;
        }

        var kinetic = Kinetic(state.TrialMomentum);
        var energy = kinetic - logDensity;
        if (!double.IsFinite(energy) || kinetic < 0)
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
