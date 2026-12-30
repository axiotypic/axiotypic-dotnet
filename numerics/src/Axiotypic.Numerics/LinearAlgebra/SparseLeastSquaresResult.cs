// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.LinearAlgebra;

/// <summary>The final LSQR iterate and its estimated residual norms.</summary>
public sealed class SparseLeastSquaresResult
{
    private readonly double[] _coefficients;

    internal SparseLeastSquaresResult(double[] coefficients, int iterations, SparseLeastSquaresStatus status,
        double residualNorm, double normalResidualNorm)
    {
        _coefficients = coefficients;
        Iterations = iterations;
        Status = status;
        ResidualNorm = residualNorm;
        NormalResidualNorm = normalResidualNorm;
    }

    /// <summary>Coefficients in design column order, owned by this result.</summary>
    public ReadOnlySpan<double> Coefficients => _coefficients;

    /// <summary>Number of completed iterations, zero if the initial point sufficed.</summary>
    public int Iterations { get; }

    /// <summary>The stopping test that ended the solve.</summary>
    public SparseLeastSquaresStatus Status { get; }

    /// <summary>Whether the iterate met either convergence test.</summary>
    public bool Converged => Status != SparseLeastSquaresStatus.IterationLimit;

    /// <summary>Estimated Euclidean length of r = b − Ax from the LSQR recurrence.</summary>
    public double ResidualNorm { get; }

    /// <summary>Estimated Euclidean length of Aᵀr from the LSQR recurrence.</summary>
    public double NormalResidualNorm { get; }
}
