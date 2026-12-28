// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.DifferentialEquations;

/// <summary>Crossing direction in the order the solver visits the endpoints.</summary>
public enum OdeEventDirection
{
    /// <summary>Detect either direction.</summary>
    Any,
    /// <summary>Detect arrival at or above zero from below, or departure from an initial zero to a positive value.</summary>
    Rising,
    /// <summary>Detect arrival at or below zero from above, or departure from an initial zero to a negative value.</summary>
    Falling,
}
