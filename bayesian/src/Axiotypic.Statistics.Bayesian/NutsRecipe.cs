// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The settings of a sampler that every study of an analysis plan shares.</summary>
/// <remarks>
/// These are the settings of <see cref="NutsOptions"/> that can change the draws, with the same defaults. The seed comes from
/// the request of each study. The number of workers does not change the draws, so <see cref="BayesianLogit.Run"/> takes it.
/// </remarks>
public sealed class NutsRecipe
{
    /// <summary>Gets the number of chains. Each has a random stream of its own. The draws of one chain never pass their check.</summary>
    public int Chains { get; init; } = 4;

    /// <summary>Gets the number of discarded transitions in each chain.</summary>
    public int Warmup { get; init; } = 500;

    /// <summary>Gets the number of retained transitions in each chain.</summary>
    public int Draws { get; init; } = 1000;

    /// <summary>Gets whether warm-up learns a scale for each coordinate. If this is true and there are fewer than 20 transitions, warm-up cannot learn them and the draws never pass their check.</summary>
    public bool AdaptMass { get; init; } = true;

    /// <summary>Gets the target mean acceptance for step-size adaptation, between 0 and 1.</summary>
    public double TargetAcceptance { get; init; } = NutsOptions.DefaultTargetAcceptance;

    /// <summary>Gets the first step size, or null to search for one.</summary>
    public double? InitialStepSize { get; init; }

    /// <summary>Gets the maximum tree depth, from 1 to 30.</summary>
    public int MaxDepth { get; init; } = 10;

    /// <summary>Gets the energy increase above which a trajectory counts as divergent.</summary>
    public double MaxEnergyIncrease { get; init; } = 1000;

    /// <summary>Gets the limits for the check of the retained draws. The plan saves them, so nobody can choose them after the fit.</summary>
    public SamplingCheckOptions Checks { get; init; } = new();

    internal void Validate()
    {
        ArgumentNullException.ThrowIfNull(Checks);
        if (ToOptions(0, -1).FindInvalid() is { } invalid)
        {
            throw new ArgumentOutOfRangeException(invalid.Setting, invalid.Value, invalid.Rule);
        }
    }

    internal NutsOptions ToOptions(ulong seed, int workers) => new(seed)
    {
        Chains = Chains,
        Warmup = Warmup,
        Draws = Draws,
        AdaptMass = AdaptMass,
        TargetAcceptance = TargetAcceptance,
        InitialStepSize = InitialStepSize,
        MaxDepth = MaxDepth,
        MaxEnergyIncrease = MaxEnergyIncrease,
        MaxDegreeOfParallelism = workers,
    };
}
