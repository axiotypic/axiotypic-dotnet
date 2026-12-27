// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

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
    /// <summary>Whether to estimate a diagonal inverse mass when warm-up has at least 20 iterations.</summary>
    public bool AdaptMass { get; init; } = true;
    /// <summary>Gets the target mean acceptance for step-size adaptation. The default is 0.9.</summary>
    /// <remarks>
    /// Choose a value strictly between zero and one. A higher target usually gives smaller steps,
    /// which can reduce divergences and increase the work per draw.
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
}
