// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.DifferentialEquations;

/// <summary>A continuous scalar function whose zeros are events along the solution.</summary>
public delegate double OdeEventFunction(double time, ReadOnlySpan<double> state);
