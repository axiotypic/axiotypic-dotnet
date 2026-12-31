// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Counts how many equations are independent, in whole numbers of any length, so nothing is rounded.</summary>
internal sealed class IntegerRank
{
    private readonly List<(int Pivot, BigInteger[] Row)> _rows = [];

    /// <summary>Gets the number of independent equations so far.</summary>
    internal int Rank => _rows.Count;

    /// <summary>Estimates the bytes for some equations, without the digits of numbers beyond Int32.</summary>
    internal static long EstimateBytes(long equations, long cells) =>
        (long)Int128.Min(24 + (16 * (Int128)Math.Min(equations, cells) * cells) + (32 * (Int128)equations), long.MaxValue);

    /// <summary>Adds the left sides of some equations. The targets have no effect.</summary>
    internal void Add(FeasibilityProblem problem, CancellationToken cancellationToken)
    {
        var equations = new List<(int Cell, long Coefficient)>[problem.Targets.Length];
        for (var i = 0; i < equations.Length; i++)
            equations[i] = [];
        for (var cell = 0; cell < problem.CellCount; cell++)
        {
            foreach (var (equation, coefficient) in problem.Cell(cell))
                equations[equation].Add((cell, coefficient));
        }

        var row = new BigInteger[problem.CellCount];
        foreach (var equation in equations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Array.Clear(row);
            foreach (var (cell, coefficient) in equation)
                row[cell] = coefficient;
            if (Reduce(row) is var pivot and >= 0)
                _rows.Add((pivot, [.. row]));
        }
    }

    // Subtract the known rows. What is left is zero if the new row is a combination of them.
    private int Reduce(BigInteger[] row)
    {
        foreach (var (pivot, known) in _rows)
        {
            if (row[pivot].IsZero)
                continue;
            var divisor = BigInteger.GreatestCommonDivisor(row[pivot], known[pivot]);
            var (scale, times) = (known[pivot] / divisor, row[pivot] / divisor);
            for (var cell = 0; cell < row.Length; cell++)
                row[cell] = (row[cell] * scale) - (known[cell] * times);
        }

        var common = row.Aggregate(BigInteger.Zero, BigInteger.GreatestCommonDivisor);
        if (common.IsZero)
            return -1;
        for (var cell = 0; cell < row.Length; cell++)
            row[cell] /= common;
        return Array.FindIndex(row, value => !value.IsZero);
    }
}
