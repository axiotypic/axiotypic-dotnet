// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Settings for <see cref="Model.FitMaximumLikelihood(BestFitOptions, IReadOnlyList{double[]}, CancellationToken)"/>.</summary>
/// <param name="Seed">The seed for the starting points, which are draws from the priors.</param>
public sealed record BestFitOptions(ulong Seed)
{
    /// <summary>Gets the number of searches, each from its own starting point. The default is 32. Use at least one.</summary>
    /// <remarks>
    /// Every search climbs to a nearby peak, which need not be the highest one. More searches make it less likely that all of
    /// them miss the highest peak, but no number rules this out.
    /// </remarks>
    public int Searches { get; init; } = 32;
}
