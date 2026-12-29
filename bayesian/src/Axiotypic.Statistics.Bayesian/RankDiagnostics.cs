// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Split-chain diagnostics for location, scale and the two tails of a scalar quantity.</summary>
public readonly record struct RankDiagnostics(
    double RankNormalizedRHat, double BulkEffectiveSampleSize, double TailEffectiveSampleSize)
{
    internal static RankDiagnostics Undefined => new(double.NaN, double.NaN, double.NaN);
}
