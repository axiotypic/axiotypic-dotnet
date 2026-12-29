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

    /// <summary>Gets the prior variance of the log odds ratio for independent coefficient priors of variance one.</summary>
    /// <remarks>
    /// Square each contrast weight and add the squares. For example, a comparison that uses the
    /// group coefficient plus twice the interaction coefficient has variance 1² + 2² = 5. If all
    /// the independent priors have common variance v, multiply the result by v. This calculation
    /// describes the prior, before fitting. Learning a center or scale can change the weights and
    /// hence the prior on the same comparison across studies.
    /// </remarks>
    public double UnitPriorVariance => PinnedPrimitives.SumOfSquares(Contrast.RowSpan(0));

    /// <summary>Gets what the study observed near the first profile.</summary>
    public ProfileSupport First { get; }

    /// <summary>Gets what the study observed near the second profile.</summary>
    public ProfileSupport Second { get; }

    /// <summary>Gets whether either profile lies outside the values that the study observed.</summary>
    public bool IsExtrapolation => !First.IsObserved || !Second.IsObserved;
}
