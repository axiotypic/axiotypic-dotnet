// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Regression;

/// <summary>A separating direction precludes a finite maximum, including a Poisson rate driven to zero.</summary>
/// <remarks>An observation that opposes the direction by no more than the possible rounding error counts as none.</remarks>
/// <param name="Iterations">The number of reweighting iterations before the solver found the direction.</param>
public sealed record Separated(int Iterations);
