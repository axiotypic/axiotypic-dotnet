// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Settings for the No-U-Turn Sampler (NUTS). Counts are per chain.</summary>
/// <param name="Seed">Starting seed for the independent random streams.</param>
/// <remarks>
/// <para>
/// NUTS uses gradients to follow a path through plausible parameter values. It can
/// extend the path until it starts to turn back. A step of the chain can therefore
/// require many smaller numerical steps. <see cref="Draws"/> counts retained positions,
/// while <see cref="MaxDepth"/> limits work within one transition.
/// </para>
/// A chain is a sequence of draws in which each step starts from the previous state. Warm-up tunes the sampler.
/// With the defaults, each of four chains discards 500 steps and keeps 1,000 draws. The resulting 4,000 draws
/// can carry less information than 4,000 independent draws because neighbors in a chain can be similar.
/// Check the fit with <see cref="ParameterDraws.CheckSampling(SamplingCheckOptions?)"/> before interpreting summaries.
/// </remarks>
public sealed record NutsOptions(ulong Seed)
{
    internal const double DefaultTargetAcceptance = 0.9;

    /// <summary>Gets the number of independent streams, indexed from zero.</summary>
    /// <remarks>
    /// One chain is enough to explore a model, but it never passes
    /// <see cref="ParameterDraws.CheckSampling(SamplingCheckOptions?)"/>. Use at least two for a fit that must pass, such as
    /// each refit of a cross-validation.
    /// </remarks>
    public int Chains { get; init; } = 4;
    /// <summary>Gets the number of steps used for tuning and then discarded. Use at least one.</summary>
    /// <remarks>
    /// With fewer than 20 steps, a fit never passes <see cref="ParameterDraws.CheckSampling(SamplingCheckOptions?)"/> unless
    /// <see cref="AdaptMass"/> is false. Twenty is only enough to learn rough scales, so prefer the default of 500.
    /// </remarks>
    public int Warmup { get; init; } = 500;
    /// <summary>Gets the number of draws to keep after warm-up in each chain. Use at least one.</summary>
    public int Draws { get; init; } = 1000;
    /// <summary>Gets whether warm-up estimates the diagonal inverse mass from the variance of each coordinate.</summary>
    /// <remarks>
    /// <para>
    /// When parameters vary on very different scales, a step that is small for one can
    /// be too large for another. Adaptation uses variation during warm-up to tune the
    /// relative distance traveled in each coordinate.
    /// </para>
    /// With fewer than 20 warm-up steps the sampler keeps the initial scales, which are all 1, and
    /// <see cref="ParameterDraws.CheckSampling(SamplingCheckOptions?)"/> does not pass. If you set this to false, the scales
    /// also stay at 1, but the check accepts that as your choice.</remarks>
    public bool AdaptMass { get; init; } = true;
    /// <summary>Gets the target mean acceptance for step-size adaptation. The default is 0.9.</summary>
    /// <remarks>
    /// Choose a value strictly between zero and one. A higher target usually gives smaller steps,
    /// which can reduce divergences and increase the work per draw. It is the target δ in
    /// <see href="https://jmlr.org/papers/v15/hoffman14a.html">Hoffman and Gelman (2014)</see>, section 3.2.
    /// </remarks>
    public double TargetAcceptance { get; init; } = DefaultTargetAcceptance;
    /// <summary>Gets the first step size. Null requests a one-step search.</summary>
    public double? InitialStepSize { get; init; }
    /// <summary>Gets the limit on how many times the sampler can double a path in one transition, from 1 to 30.</summary>
    /// <remarks>Depth d allows up to 2^d − 1 leapfrog steps. The default of 10 allows up to 1,023.</remarks>
    public int MaxDepth { get; init; } = 10;
    /// <summary>Gets the energy increase above which a trajectory counts as divergent.</summary>
    /// <remarks>This limit detects numerical failure. A value near one biases the draws, so keep the default.</remarks>
    public double MaxEnergyIncrease { get; init; } = 1000;
    /// <summary>Gets the worker limit. Use one for serial execution or −1 for the scheduler default.</summary>
    /// <remarks>
    /// Each chain takes one worker first. If there are more workers than running chains, a <see cref="CompiledModel"/>
    /// with many rows shares the rest between the chains. The limit does not change the draws.
    /// With −1, the scheduler decides how many chains run at once, which can be more than the number of processors. The
    /// chains then share as many workers as there are processors. Set a positive limit to cap both.
    /// </remarks>
    public int MaxDegreeOfParallelism { get; init; } = -1;

    // Warm-up then ends before its first window can set the scales.
    internal bool IsWarmupTooShortForScales => AdaptMass && Warmup < MassAdaptation.MinimumIterations;

    // Schedulers call this before they build a model, because a refit would otherwise report the same error for every unit.
    internal void Check(string name)
    {
        if (FindInvalid() is { } invalid)
        {
            throw new ArgumentOutOfRangeException($"{name}.{invalid.Setting}", invalid.Value, invalid.Rule);
        }
    }

    internal (string Setting, object? Value, string Rule)? FindInvalid() =>
        Chains <= 0 ? (nameof(Chains), Chains, "Use at least one chain.")
        : Warmup <= 0 ? (nameof(Warmup), Warmup, "Use at least one warm-up transition.")
        : Draws <= 0 ? (nameof(Draws), Draws, "Keep at least one draw per chain.")
        : TargetAcceptance is not (> 0 and < 1)
            ? (nameof(TargetAcceptance), TargetAcceptance, "Target acceptance must lie between zero and one.")
        : InitialStepSize is { } step && !NutsTrajectory.IsValidStepSize(step)
            ? (nameof(InitialStepSize), InitialStepSize, NutsTrajectory.StepSizeRule)
        : MaxDepth is < 1 or > NutsTrajectory.DepthLimit
            ? (nameof(MaxDepth), MaxDepth, $"The tree depth must be from 1 to {NutsTrajectory.DepthLimit}.")
        : !(MaxEnergyIncrease > 0 && double.IsFinite(MaxEnergyIncrease))
            ? (nameof(MaxEnergyIncrease), MaxEnergyIncrease, NutsTrajectory.EnergyRule)
        : MaxDegreeOfParallelism is 0 or < -1
            ? (nameof(MaxDegreeOfParallelism), MaxDegreeOfParallelism, "Use a positive worker limit, or -1 for the scheduler default.")
        : null;
}
