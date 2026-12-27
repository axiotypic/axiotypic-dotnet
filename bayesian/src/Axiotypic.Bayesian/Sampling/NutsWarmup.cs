// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian.Sampling;

// The comparison counts evaluations during the independent replay, outside the timed driver.
internal interface IStepSearchObserver
{
    void Starting(int iteration);
    void Finished();
}

/// <summary>Adapts the NUTS step size for one chain and optionally its diagonal mass.</summary>
/// <remarks>
/// The initial search and log-step updates follow Hoffman and Gelman (2014), Algorithms 4 and 6,
/// https://jmlr.org/papers/v15/hoffman14a.html. Each multinomial trajectory contributes its mean
/// acceptance over all attempted leapfrog steps, including attempts in discarded subtrees.
/// Both methods target a mean acceptance of 0.9 by default, like <see cref="NutsOptions.TargetAcceptance"/>.
/// </remarks>
public static class NutsWarmup
{
    /// <summary>Discards the warm-up transitions and returns a fixed sampler and its starting state.</summary>
    /// <remarks>
    /// A supplied initial step size skips the search. Continue the same generator for sampling.
    /// The caller's initial state is preserved. Cancellation is checked before each leapfrog step.
    /// </remarks>
    public static NutsWarmupResult Run(LeapfrogState start, IRandomSource rng, int iterations,
        double targetAcceptance = NutsOptions.DefaultTargetAcceptance, double? initialStepSize = null, int maxDepth = 10,
        double maxEnergyIncrease = 1000, CancellationToken cancellationToken = default)
        => RunCore(start, rng, iterations, targetAcceptance, initialStepSize, maxDepth, maxEnergyIncrease,
            adaptMass: false, MassSchedule.Variance, null, cancellationToken);

    /// <summary>Adapts the inverse mass from position variances in expanding windows during warm-up.</summary>
    /// <remarks>
    /// With fewer than 20 iterations the initial mass stays fixed. Each mass change triggers a new
    /// step-size search and restarts dual averaging. Only the initial search can be skipped.
    /// </remarks>
    public static NutsWarmupResult RunAdaptive(LeapfrogState start, IRandomSource rng, int iterations,
        double targetAcceptance = NutsOptions.DefaultTargetAcceptance, double? initialStepSize = null, int maxDepth = 10,
        double maxEnergyIncrease = 1000, CancellationToken cancellationToken = default)
        => RunCore(start, rng, iterations, targetAcceptance, initialStepSize, maxDepth, maxEnergyIncrease,
            adaptMass: true, MassSchedule.Variance, null, cancellationToken);

    internal static NutsWarmupResult RunChain(LeapfrogState start, IRandomSource rng, NutsOptions options,
        MassSchedule schedule, IStepSearchObserver? observer, CancellationToken cancellationToken) =>
        RunCore(start, rng, options.Warmup, options.TargetAcceptance, options.InitialStepSize, options.MaxDepth,
            options.MaxEnergyIncrease, options.AdaptMass, schedule, observer, cancellationToken);

    private static NutsWarmupResult RunCore(LeapfrogState start, IRandomSource rng, int iterations,
        double targetAcceptance, double? initialStepSize, int maxDepth, double maxEnergyIncrease,
        bool adaptMass, MassSchedule schedule, IStepSearchObserver? observer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(rng);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);
        if (targetAcceptance is not (> 0 and < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(targetAcceptance));
        }

        double Search(LeapfrogState trial, int iteration)
        {
            observer?.Starting(iteration);
            var step = FindStepSize(trial, cancellationToken);
            observer?.Finished();
            return step;
        }

        // Validate every setting before advancing a caller-owned stream.
        var sampler = new NutsTrajectory(start.Integrator, initialStepSize ?? 1, maxDepth, maxEnergyIncrease);
        cancellationToken.ThrowIfCancellationRequested();
        if (initialStepSize is null)
        {
            var trial = sampler.RefreshMomentum(start, rng);
            var step = Search(trial, 0);
            sampler = new NutsTrajectory(start.Integrator, step, maxDepth, maxEnergyIncrease);
        }

        var initial = sampler.StepSize;
        var adaptation = new DualAveraging(initial, targetAcceptance);
        var mass = adaptMass && iterations >= 20
            ? new MassAdaptation(start.Integrator.CoordinateCount, iterations, schedule) : null;
        var state = start;
        var acceptance = 0.0;
        var divergences = 0;
        var depthHits = 0;
        long steps = 0;
        for (var i = 0; i < iterations; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var transition = sampler.Transition(state, rng, cancellationToken);
            state = transition.State;
            acceptance += transition.MeanAcceptance;
            steps += transition.LeapfrogSteps;
            if (transition.Termination == NutsTermination.Divergence)
            {
                divergences++;
            }
            else if (transition.Termination == NutsTermination.MaximumDepth)
            {
                depthHits++;
            }

            if (mass?.Observe(i + 1, state) is { } inverseMass)
            {
                var integrator = state.Integrator.WithInverseMass(inverseMass);
                state = integrator.CreateState(state.Position, new double[integrator.CoordinateCount]);
                if (mass.RestartStep)
                {
                    var search = new NutsTrajectory(integrator, 1, maxDepth, maxEnergyIncrease);
                    var step = Search(search.RefreshMomentum(state, rng), i + 1);
                    adaptation = new DualAveraging(step, targetAcceptance);
                    sampler = new NutsTrajectory(integrator, step, maxDepth, maxEnergyIncrease);
                    continue;
                }
            }

            adaptation.Update(transition.MeanAcceptance);
            var next = i == iterations - 1 ? adaptation.SmoothedStepSize : adaptation.StepSize;
            if (!double.IsFinite(next) || 0.5 * next == 0)
            {
                throw new InvalidOperationException("Step-size adaptation left the representable range. Check the target and mass.");
            }

            sampler = new NutsTrajectory(state.Integrator, next, maxDepth, maxEnergyIncrease);
        }

        return new NutsWarmupResult(state, sampler, initial, iterations, acceptance / iterations,
            divergences, depthHits, steps)
        { MassUpdates = mass?.Updates ?? 0 };
    }

    // Keep position, momentum and initial Hamiltonian fixed while bracketing acceptance 1/2.
    // A failed trial counts as rejection. Never use a failed proposal to initialize a trajectory.
    internal static double FindStepSize(LeapfrogState start, CancellationToken cancellationToken) =>
        TryFindStepSize(start, cancellationToken) ?? throw new InvalidOperationException(
            "Cannot bracket an initial step size. Check the target or supply an initial step size.");

    // Null if the step leaves the representable range first.
    internal static double? TryFindStepSize(LeapfrogState start, CancellationToken cancellationToken)
    {
        var trial = start.Copy();
        var initialEnergy = start.Energy;
        var step = 1.0;
        bool? increasing = null;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            start.CopyTo(trial);
            var error = start.Integrator.TryStep(trial, step)
                ? trial.EnergyChange(initialEnergy) : double.PositiveInfinity;
            var finite = double.IsFinite(error);
            var accepted = finite && error < Math.Log(2);
            if (increasing is null)
            {
                increasing = accepted;
            }
            else if (accepted != increasing)
            {
                return finite ? step : step / 2;
            }

            step = increasing.Value ? step * 2 : step / 2;
            if (!double.IsFinite(step) || 0.5 * step == 0)
            {
                return null;
            }
        }
    }
}

/// <summary>Dual averaging for log step size with γ = 0.05, t₀ = 10 and κ = 0.75.</summary>
internal sealed class DualAveraging(double initial, double target)
{
    private readonly double _center = Math.Log(initial) + Math.Log(10);
    private int _iteration;
    private double _errorSum;
    private double _logAverage;

    internal double StepSize { get; private set; } = initial;
    internal double SmoothedStepSize => Math.Exp(_logAverage);

    internal void Update(double acceptance)
    {
        _iteration++;
        _errorSum += target - acceptance;
        var meanError = _errorSum / (_iteration + 10.0);
        var logStep = _center - Math.Sqrt(_iteration) * meanError / 0.05;
        var weight = Math.Pow(_iteration, -0.75);
        _logAverage += weight * (logStep - _logAverage);
        StepSize = Math.Exp(logStep);
    }
}
