// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Split-chain diagnostics for location, scale and the two tails of a scalar quantity.</summary>
/// <remarks>See <see href="https://doi.org/10.1214/20-BA1221">Vehtari et al. (2021)</see>, section 4 of the
/// <see href="https://arxiv.org/abs/1903.08008v5">arXiv version</see>.</remarks>
public readonly record struct RankDiagnostics(
    double RankNormalizedRHat, double BulkEffectiveSampleSize, double TailEffectiveSampleSize)
{
    internal static RankDiagnostics Undefined => new(double.NaN, double.NaN, double.NaN);
}
