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

    /// <summary>
    /// Largest change in any parameter on the first trial step. Null uses 1, or the absolute value of the parameter
    /// with the steepest slope if that is larger. Defaults to null.
    /// </summary>
    /// <remarks>
    /// Set this if the search could step over a nearby minimum. Later trials can be longer, so this does not limit the
    /// whole search. If the solver drops its saved correction pairs and starts again, it uses the same length. A length
    /// too small to change the parameter with the steepest slope is raised until it does.
    /// </remarks>
    public double? InitialStep { get; init; }

    /// <summary>Maximum number of accepted steps. Defaults to 1000.</summary>
    public int MaxIterations { get; init; } = 1000;

    /// <summary>Maximum number of objective and gradient calls, including the initial call. Defaults to 10000.</summary>
    public int MaxEvaluations { get; init; } = 10000;

    /// <summary>Maximum number of trial steps in each line search. Defaults to 40.</summary>
    public int MaxLineSearchEvaluations { get; init; } = 40;

    internal int Capacity => Math.Min(HistorySize, Math.Min(MaxIterations, MaxEvaluations));

    // The length of a step along the steepest descent direction, whose largest component is at this coordinate. The
    // default grows with the coordinate because a unit step can round away. The lower limit is at least one unit in the
    // last place.
    internal double SteepestStep(double coordinate)
    {
        var size = Math.Abs(coordinate);
        return InitialStep is { } step ? Math.Max(step, Math.ScaleB(size, -52)) : Math.Max(1, size);
    }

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
