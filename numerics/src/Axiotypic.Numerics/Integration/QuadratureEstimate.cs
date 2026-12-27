// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Integration;

/// <summary>A fixed-rule estimate using two resolutions.</summary>
/// <remarks>The value and the error are both NaN if a sample or either result is not finite.</remarks>
/// <param name="Value">The estimate at the finer resolution.</param>
/// <param name="EstimatedAbsoluteError">Estimated absolute error, not a guaranteed bound.</param>
/// <param name="Evaluations">Number of integrand calls across both resolutions.</param>
public readonly record struct QuadratureEstimate(double Value, double EstimatedAbsoluteError, int Evaluations);
