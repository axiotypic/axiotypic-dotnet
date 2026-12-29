// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>A separating direction precludes a finite maximum, including a Poisson rate driven to zero.</summary>
/// <remarks>
/// <para>
/// For example, if a binary predictor perfectly separates successes from failures, making its effect
/// larger and larger can keep improving a logistic fit. A Poisson model can have the same problem if all
/// counts in a group are zero. Increasing the iteration limit cannot create a finite maximum.
/// </para>
/// <para>An observation that opposes the direction by no more than the possible rounding error counts as none.</para>
/// <para>
/// See proposition 1 of <see href="https://doi.org/10.1080/07474938.2026.2673989">Correia, Guimarães and Zylkin (2026)</see>
/// for the conditions. The solver tests only the directions of its own steps, so it can miss separation. The result is then
/// <see cref="NotConverged"/>.
/// </para>
/// </remarks>
/// <param name="Iterations">The number of reweighting iterations before the solver found the direction.</param>
public sealed record Separated(int Iterations);
