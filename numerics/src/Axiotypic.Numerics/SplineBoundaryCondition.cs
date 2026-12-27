// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>Conditions at the ends of a cubic spline.</summary>
public enum SplineBoundaryCondition
{
    /// <summary>The first two intervals share a cubic, as do the last two.</summary>
    NotAKnot,

    /// <summary>The second derivative is zero at both endpoints.</summary>
    Natural,

    /// <summary>
    /// The first two derivatives are the same at both endpoints, so that the curve can repeat without a corner. The
    /// first and last sample values must be equal.
    /// </summary>
    Periodic,
}
