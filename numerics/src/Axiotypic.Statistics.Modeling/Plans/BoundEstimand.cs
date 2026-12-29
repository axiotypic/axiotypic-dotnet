// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>An estimand as a contrast of the coefficients of one study, with what the study observed near its profiles.</summary>
public sealed class BoundEstimand
{
    internal BoundEstimand(Estimand estimand, Contrast contrast, ProfileSupport first, ProfileSupport second) =>
        (Estimand, Contrast, First, Second) = (estimand, contrast, first, second);

    /// <summary>Gets the estimand from the plan.</summary>
    public Estimand Estimand { get; }

    /// <summary>
    /// Gets the contrast, which has one row. It is the design row of the first profile minus that of the second, so its
    /// value for a set of coefficients is the log odds ratio.
    /// </summary>
    public Contrast Contrast { get; }

    /// <summary>
    /// Gets the variance that the log odds ratio has before any data, if each coefficient has an independent prior with
    /// variance 1.
    /// </summary>
    /// <remarks>
    /// This is the sum of the squared weights in <see cref="Contrast"/>. If every prior has another variance, multiply by it.
    /// A center or a divisor that the plan learns from each study changes the weights. The same prior on the coefficients is
    /// then another prior on the estimand, and this value shows by how much. An estimate that uses no prior does not change.
    /// </remarks>
    public double UnitPriorVariance => PinnedPrimitives.SumOfSquares(Contrast.RowSpan(0));

    /// <summary>Gets what the study observed near the first profile.</summary>
    public ProfileSupport First { get; }

    /// <summary>Gets what the study observed near the second profile.</summary>
    public ProfileSupport Second { get; }

    /// <summary>Gets whether either profile lies outside the values that the study observed.</summary>
    public bool IsExtrapolation => !First.IsObserved || !Second.IsObserved;
}
