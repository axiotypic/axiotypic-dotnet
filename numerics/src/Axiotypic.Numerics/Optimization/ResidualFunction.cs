// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

/// <summary>Writes all residuals at the supplied point for a fit with numerical derivatives.</summary>
/// <param name="point">Current parameter vector.</param>
/// <param name="residuals">Destination for one residual per observation.</param>
public delegate void ResidualFunction(ReadOnlySpan<double> point, Span<double> residuals);
