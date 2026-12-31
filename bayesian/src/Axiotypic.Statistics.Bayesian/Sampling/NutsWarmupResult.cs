// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>Final warm-up state, frozen sampling settings and aggregate diagnostics. No draws are retained.</summary>
/// <param name="State">Endpoint to pass to the first sampling transition.</param>
/// <param name="Trajectory">Fixed-step trajectory using the smoothed step size and the final diagonal mass.</param>
/// <param name="InitialStepSize">First step size used, either supplied or found by a one-step search.</param>
/// <param name="Iterations">Number of discarded transitions.</param>
/// <param name="MeanAcceptance">Average of the per-transition acceptance statistics.</param>
/// <param name="Divergences">Transitions stopped by divergence during warm-up.</param>
/// <param name="MaximumDepthHits">Transitions stopped at the depth limit during warm-up.</param>
/// <param name="LeapfrogSteps">Total attempts during warm-up, excluding step-size searches.</param>
public sealed record NutsWarmupResult(LeapfrogState State, NutsTrajectory Trajectory, double InitialStepSize,
    int Iterations, double MeanAcceptance, int Divergences, int MaximumDepthHits, long LeapfrogSteps)
{
    /// <summary>Gets the number of completed diagonal mass estimation windows.</summary>
    public int MassUpdates { get; internal init; }

    internal WarmupRecord ToRecord() => new(InitialStepSize, Trajectory.StepSize, [.. Trajectory.Integrator.InverseMass],
        MassUpdates, MeanAcceptance, Divergences, MaximumDepthHits, LeapfrogSteps);
}
