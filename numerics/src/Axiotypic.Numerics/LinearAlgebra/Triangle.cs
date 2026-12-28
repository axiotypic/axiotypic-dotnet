// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.LinearAlgebra;

/// <summary>
/// The triangle of a square matrix that an operation reads. For a triangular solve, this is before any transposition.
/// </summary>
public enum Triangle
{
    /// <summary>Use entries on and below the diagonal.</summary>
    Lower,
    /// <summary>Use entries on and above the diagonal.</summary>
    Upper,
}
