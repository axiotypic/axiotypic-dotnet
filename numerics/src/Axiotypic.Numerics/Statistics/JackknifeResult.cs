// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Statistics;

/// <summary>Estimates from a delete-one <see cref="Jackknife"/>.</summary>
public readonly record struct JackknifeResult
{
    /// <summary>Gets the statistic evaluated on the original sample.</summary>
    public required double Estimate { get; init; }

    /// <summary>Gets the estimated bias of the statistic.</summary>
    public required double Bias { get; init; }

    /// <summary>Gets the full-sample estimate less the estimated bias.</summary>
    public double BiasCorrectedEstimate => Estimate - Bias;

    /// <summary>Gets the jackknife standard error of the statistic.</summary>
    public required double StandardError { get; init; }
}
