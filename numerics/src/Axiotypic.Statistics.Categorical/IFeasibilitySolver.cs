// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Searches for proofs. The caller checks them, so a solver cannot settle a cell by itself.</summary>
internal interface IFeasibilitySolver
{
    /// <summary>Looks for the largest set of cells that can be positive, and a reason why the others cannot.</summary>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    FeasibilityAnswer Solve(FeasibilityProblem problem, SupportOptions options, CancellationToken cancellationToken);
}

/// <summary>The proofs that a solver claims to have.</summary>
/// <param name="Witness">Nonnegative numbers w with A w = <paramref name="Scale"/> t, or null if there are none.</param>
/// <param name="Scale">A positive number.</param>
/// <param name="Weights">
/// One weight y for each equation, or null if the search stopped early. With a witness, yᵀt is zero and yᵀA is positive for
/// each cell where the witness is zero. Without one, yᵀt is negative. No cell has a negative yᵀA in either case.
/// </param>
/// <param name="Stopped">The limit that ended the search, or null if it finished.</param>
/// <param name="Pivots">The number of pivots made.</param>
internal sealed record FeasibilityAnswer(
    BigInteger[]? Witness, BigInteger Scale, BigInteger[]? Weights, SupportError? Stopped, int Pivots);
