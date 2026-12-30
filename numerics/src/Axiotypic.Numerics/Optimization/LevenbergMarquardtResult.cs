// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

/// <summary>The last accepted point and diagnostics of a nonlinear least-squares fit.</summary>
public sealed class LevenbergMarquardtResult
{
    internal LevenbergMarquardtResult(double[] point, double[] residuals, double residualNorm,
        int iterations, int evaluations, SolverStatus status, ReadOnlyMemory<ActiveBound> activeBounds)
    {
        Point = point;
        Residuals = residuals;
        ResidualNorm = residualNorm;
        Iterations = iterations;
        Evaluations = evaluations;
        Status = status;
        ActiveBounds = activeBounds;
    }

    /// <summary>Parameter estimates, or the feasible starting point if no step was accepted.</summary>
    public ReadOnlyMemory<double> Point { get; }

    /// <summary>
    /// One entry per parameter for a bounded fit, empty for an unconstrained fit.
    /// Exact equality with an endpoint determines the entry, even if the fit did not converge.
    /// </summary>
    public ReadOnlyMemory<ActiveBound> ActiveBounds { get; }

    /// <summary>The residuals evaluated at <see cref="Point"/>.</summary>
    public ReadOnlyMemory<double> Residuals { get; }

    /// <summary>Euclidean norm of the residual vector.</summary>
    public double ResidualNorm { get; }

    /// <summary>Half the sum of squared residuals. This can overflow even when the norm is finite.</summary>
    public double Cost => 0.5 * ResidualNorm * ResidualNorm;

    /// <summary>Number of accepted steps.</summary>
    public int Iterations { get; }

    /// <summary>Total callback count, including rejected trials and numerical derivatives.</summary>
    public int Evaluations { get; }

    /// <summary>Reason the fit stopped.</summary>
    public SolverStatus Status { get; }

    /// <summary>Whether the solver met a stopping criterion.</summary>
    public bool Converged => Status == SolverStatus.Converged;
}
