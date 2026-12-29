// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Settings for independent NUTS chains. Counts are per chain.</summary>
public sealed record NutsOptions(ulong Seed)
{
    internal const double DefaultTargetAcceptance = 0.9;

    /// <summary>Gets the number of independent streams, indexed from zero.</summary>
    public int Chains { get; init; } = 4;
    /// <summary>Gets the number of discarded transitions.</summary>
    public int Warmup { get; init; } = 500;
    /// <summary>Gets the number of retained transitions.</summary>
    public int Draws { get; init; } = 1000;
    /// <summary>Whether warm-up learns a scale for each coordinate, the diagonal of the inverse mass. It needs at least 20 transitions.</summary>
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
    /// <summary>Gets the maximum tree depth.</summary>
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
