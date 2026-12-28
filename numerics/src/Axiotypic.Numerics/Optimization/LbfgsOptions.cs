// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

/// <summary>Memory, convergence and work limits for L-BFGS and L-BFGS-B.</summary>
public sealed record LbfgsOptions
{
    /// <summary>Maximum number of correction pairs. Defaults to 10.</summary>
    public int HistorySize { get; init; } = 10;

    /// <summary>
    /// Absolute tolerance on the gradient infinity norm. L-BFGS-B uses the projected gradient.
    /// Defaults to 1e-6.
    /// </summary>
    public double GradientTolerance { get; init; } = 1e-6;

    /// <summary>Maximum number of accepted steps. Defaults to 1000.</summary>
    public int MaxIterations { get; init; } = 1000;

    /// <summary>Maximum number of objective and gradient calls, including the initial call. Defaults to 10000.</summary>
    public int MaxEvaluations { get; init; } = 10000;

    /// <summary>Maximum number of trial steps in each line search. Defaults to 40.</summary>
    public int MaxLineSearchEvaluations { get; init; } = 40;

    internal int Capacity => Math.Min(HistorySize, Math.Min(MaxIterations, MaxEvaluations));

    // Check a finite iterate before saving a correction pair that only the next step would use.
    internal SolverStatus? Stop(double norm, int iterations, int evaluations)
    {
        if (norm <= GradientTolerance)
        {
            return SolverStatus.Converged;
        }

        if (iterations == MaxIterations)
        {
            return SolverStatus.IterationLimit;
        }

        return evaluations == MaxEvaluations ? SolverStatus.EvaluationLimit : null;
    }
}
