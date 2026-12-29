// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Draws one count of a <see cref="CustomCountDistribution"/>.</summary>
/// <param name="inputs">The current input values for this row, in declaration order.</param>
/// <param name="rng">The model's random stream. Use it only during the call.</param>
/// <returns>A count of zero or more.</returns>
public delegate int CountDrawFunction(ReadOnlySpan<double> inputs, IRandomSource rng);
