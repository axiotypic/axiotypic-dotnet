// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

/// <summary>The final iterate and diagnostics of an L-BFGS search.</summary>
public sealed class LbfgsResult
{
    internal LbfgsResult(double[] point, double value, double gradientNorm,
        int iterations, int evaluations, SolverStatus status)
    {
        Point = point;
        Value = value;
        GradientNorm = gradientNorm;
        Iterations = iterations;
        Evaluations = evaluations;
        Status = status;
    }

    /// <summary>The last accepted point, or a copy of the starting point if no step was accepted.</summary>
    public ReadOnlyMemory<double> Point { get; }

    /// <summary>The objective at <see cref="Point"/>.</summary>
    public double Value { get; }

    /// <summary>The infinity norm of the gradient at <see cref="Point"/>.</summary>
    public double GradientNorm { get; }

    /// <summary>The number of accepted steps.</summary>
    public int Iterations { get; }

    /// <summary>The total number of calls to the objective, including rejected trials and the initial call.</summary>
    public int Evaluations { get; }

    /// <summary>The reason the search stopped.</summary>
    public SolverStatus Status { get; }

    /// <summary>Whether the gradient norm met the requested tolerance at a finite objective.</summary>
    public bool Converged => Status == SolverStatus.Converged;
}
