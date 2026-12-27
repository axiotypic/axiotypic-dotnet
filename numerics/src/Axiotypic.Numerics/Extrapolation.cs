// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>How to evaluate a curve outside its sample interval.</summary>
public enum Extrapolation
{
    /// <summary>Return NaN.</summary>
    None,

    /// <summary>Return the value at the nearest endpoint.</summary>
    Clamp,

    /// <summary>Continue the polynomial from the nearest interval.</summary>
    Extend,

    /// <summary>Continue in a straight line with the slope at the nearest endpoint.</summary>
    Tangent,

    /// <summary>Repeat the curve. The period is the distance from the first knot to the last.</summary>
    Periodic,
}
