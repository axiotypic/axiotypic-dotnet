// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>The iteration limit or numerical precision prevented a reliable fit.</summary>
/// <remarks>
/// The solver could not establish convergence. Check the scale of the predictors and, for counts, whether
/// a predictor separates the outcomes. More iterations can help if the search was still improving when
/// it reached its limit. A Gaussian mixed model also gives this if its offsets are so large that rounding would change the
/// fitted means. Subtract a multiple of a predictor from them, or a common number if there is an intercept. That changes only
/// one coefficient. With few rows, the coefficients and the groups may be able to match every response. The likelihood of a
/// Gaussian mixed model can then have no maximum. Restricted maximum likelihood is less prone to this than maximum likelihood.
/// </remarks>
/// <param name="Iterations">
/// The number of iterations before the solver stopped. A mixed model starts from a fixed-effects fit. If that fit
/// does not converge, this counts its iterations.
/// </param>
public sealed record NotConverged(int Iterations)
{
    /// <summary>
    /// Gets the projected gradient infinity norm in predictor-scaled coordinates where a mixed-model search stopped,
    /// or null if there was no such search.
    /// </summary>
    public double? ProjectedGradientNorm { get; init; }
}
