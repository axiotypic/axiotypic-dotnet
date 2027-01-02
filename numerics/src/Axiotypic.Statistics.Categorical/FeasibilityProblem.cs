// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Equations A m = t in whole numbers, for unknown numbers m that must not be negative.</summary>
/// <remarks>Each unknown is a cell, and each equation gives one total. Only nonzero coefficients are stored.</remarks>
/// <typeparam name="T">The type of a coefficient, which the calculations can convert to a longer one.</typeparam>
internal class FeasibilityProblem<T> where T : struct, IBinaryInteger<T>
{
    private readonly (int Equation, T Coefficient)[][] _cells;
    private readonly T[] _targets;

    /// <summary>Keeps both arrays without copying them.</summary>
    internal FeasibilityProblem((int Equation, T Coefficient)[][] cells, T[] targets) =>
        (_cells, _targets) = (cells, targets);

    internal int CellCount => _cells.Length;

    internal ReadOnlySpan<T> Targets => _targets;

    internal ReadOnlySpan<(int Equation, T Coefficient)> Cell(int cell) => _cells[cell];

    /// <summary>Gets the coefficients of some of the cells without copying them.</summary>
    protected (int Equation, T Coefficient)[][] Select(ReadOnlySpan<int> cells)
    {
        var kept = new (int, T)[cells.Length][];
        for (var i = 0; i < kept.Length; i++)
            kept[i] = _cells[cells[i]];
        return kept;
    }
}

/// <summary>Equations for the margins of a table. Each unknown is a count.</summary>
/// <param name="cells">The coefficients of each cell, kept without a copy.</param>
/// <param name="targets">The margin totals, kept without a copy.</param>
internal sealed class FeasibilityProblem((int Equation, long Coefficient)[][] cells, long[] targets)
    : FeasibilityProblem<long>(cells, targets)
{
    /// <summary>Keeps every equation and only some of the cells. The other cells are then zero.</summary>
    internal FeasibilityProblem Restrict(ReadOnlySpan<int> cells, long[] targets) => new(Select(cells), targets);
}
