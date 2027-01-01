// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>A selected endpoint and diagnostics for one trajectory.</summary>
/// <param name="State">An independent state with a cached density and gradient at the selected position.</param>
/// <param name="Termination">The reason expansion stopped.</param>
/// <param name="Depth">Number of complete doublings admitted, including one that turns the full trajectory.</param>
/// <param name="LeapfrogSteps">
/// All attempted steps, including those in discarded subtrees. The count lies between 2^Depth − 1 and 2^(Depth + 1) − 1.
/// </param>
/// <param name="MeanAcceptance">Mean of min(1, exp(H₀ − H)) over attempts. Invalid steps contribute zero.</param>
/// <param name="MaximumEnergyIncrease">Largest positive H − H₀, zero if none, or infinity for a failed step.</param>
public sealed record NutsTransition(LeapfrogState State, NutsTermination Termination, int Depth,
    int LeapfrogSteps, double MeanAcceptance, double MaximumEnergyIncrease);
