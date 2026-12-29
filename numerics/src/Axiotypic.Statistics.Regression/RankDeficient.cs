// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The design has more columns than observations or failed a numerical rank check.</summary>
/// <remarks>
/// The observations cannot reliably distinguish all the coefficients. For example, doubling one column
/// to make another lets many pairs of coefficients give the same predictions. For a fixed-effects
/// model, <see cref="GeneralizedLinearModel.FitEstimable"/> can still estimate some combinations.
/// </remarks>
public sealed record RankDeficient
{
    /// <summary>Gets the first column that is a combination of the columns before it, apart from rounding.</summary>
    /// <remarks>
    /// <para>
    /// This is the first of <see cref="DesignRank.AliasedColumns"/> at the default tolerance. If it repeats the columns before
    /// it, remove it. A real predictor can also be refused, if its values or those of an earlier column are too close together
    /// for their size. An example is time stamps within a few milliseconds. Then subtract the first value from each. Beside a
    /// start time, use a duration instead of an end time.
    /// </para>
    /// <para>
    /// It is null for a design with more columns than observations, for one that only the solver refuses, for a count model,
    /// for the varying columns of a mixed model and for <see cref="GeneralizedLinearModel.FitEstimable"/>.
    /// </para>
    /// </remarks>
    public DesignColumn? AliasedColumn { get; init; }
}
