// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>The iteration limit or numerical precision prevented a reliable fit.</summary>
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
