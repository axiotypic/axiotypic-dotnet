// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

/// <summary>Diagnostics of the new transitions, separate from the original sampler and the weight check.</summary>
/// <remarks><c>StepSize</c> is the step of every recorded move, whether the caller fixed it or the call tuned it.</remarks>
public sealed record MoveDiagnostics(int MovesPerParticle, double StepSize, int MaxDepth, long Transitions,
    long Divergences, long MaximumDepthHits, double MeanAcceptance, double ParentAcceptanceRate, int DistinctParents)
{
    /// <summary>Gets the number of finite-weight proposals outside the numerical domain of the NUTS target.</summary>
    public int RejectedStarts { get; internal init; }

    /// <summary>Gets the fraction of raw selection mass excluded by the conditional target check.</summary>
    /// <remarks>Each chain selects on its own, so this is the average of the fractions of the chains.</remarks>
    public double RejectedMass { get; internal init; }

    /// <summary>Gets how the call chose the step size and the scales, or null if the caller fixed the step size.</summary>
    /// <remarks>With a fixed step size every new parameter has a scale of one.</remarks>
    public MoveTuning? Tuning { get; internal init; }

    // Whether the moves left too many draws where they started, so that the result is still a set of copies.
    // With a fixed step size this is an estimate. A draw stays in place through a sweep with a probability of about one
    // minus its acceptance. The mean over all draws can hide a single chain that never moved.
    internal bool LeftDrawsInPlace => Tuning is { } tuning ? !tuning.Succeeded
        : Math.Pow(1 - MeanAcceptance, MovesPerParticle) > MoveTuning.UnmovedLimit;
}
