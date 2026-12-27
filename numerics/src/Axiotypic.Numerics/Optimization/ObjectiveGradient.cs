// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

/// <summary>Returns a scalar objective at <paramref name="point"/> and writes its gradient.</summary>
/// <param name="point">The current parameter values.</param>
/// <param name="gradient">Write each partial derivative in parameter order, replacing every entry.</param>
public delegate double ObjectiveGradient(ReadOnlySpan<double> point, Span<double> gradient);
