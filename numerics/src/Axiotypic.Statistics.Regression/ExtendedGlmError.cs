// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>Why <see cref="Glm"/> produced no estimates.</summary>
public enum ExtendedGlmError
{
    /// <summary>The specification has missing values.</summary>
    MissingData,
    /// <summary>The columns are linearly dependent or too close to it, or there are more columns than observed rows.</summary>
    RankDeficient,
    /// <summary>The likelihood has no finite maximum.</summary>
    Separated,
    /// <summary>The solver stopped at its iteration limit, or rounding prevented a reliable fit.</summary>
    /// <remarks>
    /// With a link such as <see cref="MeanLink.Identity"/>, this can also mean that the best mean of a row is at the end of its
    /// range, for example at zero.
    /// </remarks>
    NotConverged,
    /// <summary>The solver found no coefficients that give every row a mean that the link and the variance law allow.</summary>
    /// <remarks>
    /// For example, gamma data have positive means. With <see cref="MeanLink.Identity"/> and without an intercept, a predictor
    /// of both signs gives a negative mean to some row. Add an intercept or use <see cref="MeanLink.Log"/>.
    /// </remarks>
    ImpossibleMean,
}
