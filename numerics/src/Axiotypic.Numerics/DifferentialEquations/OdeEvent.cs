// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.DifferentialEquations;

/// <summary>Detect a zero of a continuous function, optionally stopping integration there.</summary>
/// <remarks>
/// The solver detects at most one crossing per function per step. Reduce MaxStep to separate crossings.
/// An undirected initial zero counts immediately. A directed initial zero needs a nonzero value at the first
/// accepted endpoint to establish direction. Later endpoint zeros count only on arrival.
/// <para>
/// The solver looks for a change of sign over each step and then searches inside the step, as in the
/// <see href="https://github.com/LLNL/sundials/blob/v7.1.1/doc/cvode/guide/source/Mathematics.rst">guide to CVODE, section
/// "Rootfinding"</see>. It searches with <see cref="Axiotypic.Numerics.Optimization.RootFinding.Brent"/>.
/// </para>
/// </remarks>
public sealed record OdeEvent(OdeEventFunction Function, OdeEventDirection Direction = OdeEventDirection.Any,
    bool IsTerminal = false);
