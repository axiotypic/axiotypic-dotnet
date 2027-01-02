// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Checks proofs against the original equations. It shares no code with a solver and rounds nothing.</summary>
internal static class FeasibilityProof
{
    /// <summary>Gets whether w is nonnegative and A w equals a positive scale times the targets.</summary>
    internal static bool IsWitness(FeasibilityProblem problem, ReadOnlySpan<BigInteger> witness, BigInteger scale)
    {
        if (witness.Length != problem.CellCount || scale.Sign <= 0)
            return false;

        var totals = new BigInteger[problem.Targets.Length];
        for (var cell = 0; cell < witness.Length; cell++)
        {
            if (witness[cell].Sign < 0)
                return false;
            foreach (var (equation, coefficient) in problem.Cell(cell))
                totals[equation] += coefficient * witness[cell];
        }

        for (var i = 0; i < totals.Length; i++)
        {
            if (totals[i] != scale * problem.Targets[i])
                return false;
        }

        return true;
    }

    /// <summary>Gets yᵀA, the sum of the weights that each cell receives.</summary>
    internal static BigInteger[] CellSums<T>(FeasibilityProblem<T> problem, ReadOnlySpan<BigInteger> weights)
        where T : struct, IBinaryInteger<T>
    {
        var sums = new BigInteger[problem.CellCount];
        for (var cell = 0; cell < sums.Length; cell++)
        {
            foreach (var (equation, coefficient) in problem.Cell(cell))
                sums[cell] += BigInteger.CreateChecked(coefficient) * weights[equation];
        }

        return sums;
    }

    /// <summary>Gets the sign of yᵀt if no cell has a negative yᵀA, and otherwise null.</summary>
    /// <remarks>
    /// Zero proves that each cell with a positive sum is zero. A negative sign proves that the equations have no solution.
    /// </remarks>
    internal static int? Sign<T>(FeasibilityProblem<T> problem, ReadOnlySpan<BigInteger> weights)
        where T : struct, IBinaryInteger<T>
    {
        if (weights.Length != problem.Targets.Length)
            return null;
        foreach (var sum in CellSums(problem, weights))
        {
            if (sum.Sign < 0)
                return null;
        }

        BigInteger total = 0;
        for (var i = 0; i < weights.Length; i++)
            total += weights[i] * BigInteger.CreateChecked(problem.Targets[i]);
        return total.Sign;
    }
}
