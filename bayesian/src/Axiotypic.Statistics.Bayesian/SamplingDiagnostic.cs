// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A measure that <see cref="ParameterDraws.CheckSampling"/> checks.</summary>
public enum SamplingDiagnostic
{
    /// <summary>Number of divergent transitions in one chain.</summary>
    Divergences,
    /// <summary>Number of transitions stopped by the depth limit in one chain.</summary>
    MaximumDepthHits,
    /// <summary>Rank-normalized split R-hat of one quantity.</summary>
    RankNormalizedRHat,
    /// <summary>Effective sample size in the bulk of one quantity.</summary>
    BulkEffectiveSampleSize,
    /// <summary>Effective sample size in the tails of one quantity.</summary>
    TailEffectiveSampleSize,
    /// <summary>Energy-based fraction of missing information of one chain.</summary>
    Ebfmi,
}
