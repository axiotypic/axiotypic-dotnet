// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Draws one value of a <see cref="CustomDistribution"/> on its original scale.</summary>
/// <param name="inputs">The current input values for this element, in declaration order.</param>
/// <param name="rng">The model's random stream. Use it only during the call.</param>
/// <returns>A finite value in the interior of the support.</returns>
public delegate double DrawFunction(ReadOnlySpan<double> inputs, IRandomSource rng);
