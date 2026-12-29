// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Reliability of the current importance ratios aggregated by original draw across all chains.</summary>
/// <remarks>
/// A draw with high weight has more influence on a weighted estimate. If 100 original draws have equal
/// total weight, the effective sample size here is 100. If one draw has all the weight, it is 1. This
/// measures how concentrated the weights are, before accounting for dependence between successive draws.
/// <para>
/// The Pareto tail check looks for a few unusually large weights. A pass cannot detect important regions
/// that none of the original draws reached.
/// </para>
/// </remarks>
/// <param name="EffectiveSampleSize">Inverse sum of squared source masses, before accounting for serial dependence.</param>
/// <param name="MaximumWeight">Largest total normalized weight of one original draw and its descendants.</param>
/// <param name="ParetoK">The shape of the tail. It is negative infinity if all ratios are equal, NaN if the whole tail holds the largest ratio, and positive infinity if the tail cannot be fitted.</param>
/// <param name="Threshold">Sample-size dependent warning threshold.</param>
/// <param name="Smoothed">Whether a fitted Pareto tail was used for estimates.</param>
public sealed record WeightCheck(double EffectiveSampleSize, double MaximumWeight, double ParetoK,
    double Threshold, bool Smoothed)
{
    /// <summary>Whether the maximum spans the whole nominal tail and its cutoff in a nonconstant sample.</summary>
    public bool HasTiedMaximum { get; internal init; }

    /// <summary>Whether the source weights pass the tail check.</summary>
    /// <remarks>
    /// A fitted tail passes when its shape is below <see cref="Threshold"/>. Equal ratios
    /// give negative infinity and pass unless only one source remains. In that case the
    /// threshold is also negative infinity. A tied maximum covering the whole tail and cutoff
    /// also passes, even though the shape is undefined. Inspect <see cref="EffectiveSampleSize"/>
    /// and <see cref="MaximumWeight"/> separately. This flag imposes no minimum effective count.
    /// </remarks>
    public bool Passed => HasTiedMaximum || ParetoK < Threshold;
}
