// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

/// <summary>The outcome of a scalar minimisation or root search.</summary>
/// <param name="X">The reported location. Check <see cref="Status"/> before using the estimate.</param>
/// <param name="Value">The function value at <paramref name="X"/>.</param>
/// <param name="LowerBound">The lower end of the final search interval.</param>
/// <param name="UpperBound">The upper end of the final search interval.</param>
/// <param name="Iterations">The number of search iterations after initialisation.</param>
/// <param name="Evaluations">The total number of function calls, including initialisation.</param>
/// <param name="Status">The reason the search stopped.</param>
public readonly record struct ScalarSolverResult(
    double X,
    double Value,
    double LowerBound,
    double UpperBound,
    int Iterations,
    int Evaluations,
    SolverStatus Status)
{
    /// <summary>Gets whether the search met its stopping criterion.</summary>
    public bool Converged => Status == SolverStatus.Converged;
}
