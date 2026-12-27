// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.DifferentialEquations;

/// <summary>Explicit methods for non-stiff ordinary differential equations.</summary>
public enum OdeMethod
{
    /// <summary>First-order forward Euler, fixed step.</summary>
    Euler,
    /// <summary>Second-order explicit midpoint, fixed step.</summary>
    Midpoint,
    /// <summary>Classical fourth-order Runge–Kutta, fixed step.</summary>
    RK4,
    /// <summary>Adaptive Bogacki–Shampine pair of orders three and two.</summary>
    RK23,
    /// <summary>Adaptive Dormand–Prince pair of orders five and four.</summary>
    RK45,
}
