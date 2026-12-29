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
    /// <remarks>See the <see href="https://dlmf.nist.gov/3.7">NIST Digital Library of Mathematical Functions,
    /// section 3.7(v)</see>.</remarks>
    RK4,
    /// <summary>Adaptive Bogacki–Shampine pair of orders three and two.</summary>
    /// <remarks>See <see href="https://doi.org/10.1016/0893-9659(89)90079-7">Bogacki and Shampine (1989)</see>.</remarks>
    RK23,
    /// <summary>Adaptive Dormand–Prince pair of orders five and four.</summary>
    /// <remarks>See <see href="https://doi.org/10.1016/0771-050X(80)90013-3">Dormand and Prince (1980)</see>. Values between
    /// the steps come from the polynomial of
    /// <see href="https://doi.org/10.1090/S0025-5718-1986-0815836-3">Shampine (1986)</see>.</remarks>
    RK45,
}
