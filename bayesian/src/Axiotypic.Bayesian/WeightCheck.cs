// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

/// <summary>Reliability of the current importance ratios aggregated by original draw across all chains.</summary>
/// <param name="EffectiveSampleSize">Inverse sum of squared source masses, before accounting for serial dependence.</param>
/// <param name="MaximumWeight">Largest total normalized weight of one original draw and its descendants.</param>
/// <param name="ParetoK">Tail shape, negative infinity for constant ratios, NaN for a shared maximum across the tail and positive infinity for an unresolved tail.</param>
/// <param name="Threshold">Sample-size dependent warning threshold.</param>
/// <param name="Smoothed">Whether a fitted Pareto tail was used for estimates.</param>
public sealed record WeightCheck(double EffectiveSampleSize, double MaximumWeight, double ParetoK,
    double Threshold, bool Smoothed)
{
    /// <summary>Whether the maximum spans the whole nominal tail and its cutoff in a nonconstant sample.</summary>
    public bool HasTiedMaximum { get; internal init; }

    /// <summary>Whether the source weights pass the tail check.</summary>
    public bool Passed => HasTiedMaximum || ParetoK < Threshold;
}
