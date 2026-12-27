// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.DifferentialEquations;

/// <summary>Crossing direction in the order the solver visits the endpoints.</summary>
public enum OdeEventDirection
{
    /// <summary>Detect either direction.</summary>
    Any,
    /// <summary>Detect a change from negative to positive.</summary>
    Rising,
    /// <summary>Detect a change from positive to negative.</summary>
    Falling,
}
