// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

/// <summary>Writes all residuals and their first derivatives at the supplied point.</summary>
/// <param name="point">Current parameter vector.</param>
/// <param name="residuals">Destination for one residual per observation.</param>
/// <param name="jacobian">
/// Row-major derivatives. Write the derivative of residual i with respect to parameter j
/// at <c>i * point.Length + j</c>.
/// </param>
public delegate void ResidualJacobian(ReadOnlySpan<double> point, Span<double> residuals, Span<double> jacobian);
