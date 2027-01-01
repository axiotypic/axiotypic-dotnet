// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A measure that <see cref="ParameterDraws.CheckSampling(SamplingCheckOptions?)"/> checks.</summary>
/// <remarks>
/// R-hat checks whether chains agree. Bulk effective sample size measures the
/// information in the middle of the distribution, while tail effective sample size
/// focuses on the extremes. Divergences, depth limits and the energy diagnostic
/// describe how individual chains moved. The number of warm-up steps shows whether
/// the sampler could learn a scale for each parameter before it kept any draws.
/// </remarks>
public enum SamplingDiagnostic
{
    /// <summary>Number of divergent transitions in one chain.</summary>
    Divergences,
    /// <summary>Number of transitions stopped by the depth limit in one chain.</summary>
    MaximumDepthHits,
    /// <summary>Rank-normalized split R-hat of one quantity. With one chain it compares only the two halves.</summary>
    RankNormalizedRHat,
    /// <summary>Effective sample size in the bulk of one quantity.</summary>
    BulkEffectiveSampleSize,
    /// <summary>Effective sample size in the tails of one quantity.</summary>
    TailEffectiveSampleSize,
    /// <summary>Energy-based fraction of missing information of one chain.</summary>
    Ebfmi,
    /// <summary>Number of warm-up steps in each chain, if warm-up had to learn a scale for each parameter.</summary>
    WarmupSteps,
}
