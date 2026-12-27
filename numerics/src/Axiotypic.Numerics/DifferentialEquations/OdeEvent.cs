// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.DifferentialEquations;

/// <summary>Detect a zero of a continuous function, optionally stopping integration there.</summary>
/// <remarks>
/// Each accepted step brackets at most one root per function. Reduce MaxStep to separate crossings. An undirected event
/// that is zero at the initial time occurs there. A directed one takes its direction from the sign at the end of the
/// first accepted step.
/// </remarks>
public sealed record OdeEvent(OdeEventFunction Function, OdeEventDirection Direction = OdeEventDirection.Any,
    bool IsTerminal = false);
