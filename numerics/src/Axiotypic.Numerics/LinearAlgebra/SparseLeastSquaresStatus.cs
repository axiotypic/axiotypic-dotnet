// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.LinearAlgebra;

/// <summary>The reason LSQR stopped.</summary>
public enum SparseLeastSquaresStatus
{
    /// <summary>The estimated residual is small enough for a compatible system.</summary>
    ResidualTolerance,

    /// <summary>The estimated residual is sufficiently close to orthogonal to the columns.</summary>
    NormalResidualTolerance,

    /// <summary>The iteration limit was reached without meeting either tolerance.</summary>
    IterationLimit,
}
