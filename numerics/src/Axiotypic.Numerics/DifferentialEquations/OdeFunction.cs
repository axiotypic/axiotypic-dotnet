// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.DifferentialEquations;

/// <summary>Writes every component of dy/dt at the supplied time and state.</summary>
public delegate void OdeFunction(double time, ReadOnlySpan<double> state, Span<double> derivative);
