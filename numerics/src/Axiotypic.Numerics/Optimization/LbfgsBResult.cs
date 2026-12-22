// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

/// <summary>The last accepted iterate and diagnostics of a box-constrained L-BFGS-B search.</summary>
public sealed class LbfgsBResult
{
    internal LbfgsBResult(ReadOnlyMemory<double> point, double value, double projectedGradientNorm,
        int iterations, int evaluations, SolverStatus status)
    {
        Point = point;
        Value = value;
        ProjectedGradientNorm = projectedGradientNorm;
        Iterations = iterations;
        Evaluations = evaluations;
        Status = status;
    }

    /// <summary>The last accepted point, or the projected starting point if no step was accepted.</summary>
    public ReadOnlyMemory<double> Point { get; }

    /// <summary>The objective at <see cref="Point"/>.</summary>
    public double Value { get; }

    /// <summary>The infinity norm of x − project(x − gradient) on the specified box.</summary>
    public double ProjectedGradientNorm { get; }

    /// <summary>The number of accepted steps.</summary>
    public int Iterations { get; }

    /// <summary>The number of objective calls, including the initial point and rejected trials.</summary>
    public int Evaluations { get; }

    /// <summary>The stopping reason.</summary>
    public SolverStatus Status { get; }

    /// <summary>Whether the projected gradient met the requested tolerance at a finite objective.</summary>
    public bool Converged => Status == SolverStatus.Converged;
}
