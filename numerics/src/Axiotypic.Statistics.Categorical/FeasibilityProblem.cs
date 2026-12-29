// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Equations A m = t in whole numbers, for unknown numbers m that must not be negative.</summary>
/// <remarks>Each unknown is a cell, and each equation gives one margin total. Only nonzero coefficients are stored.</remarks>
internal sealed class FeasibilityProblem
{
    private readonly (int Equation, long Coefficient)[][] _cells;
    private readonly long[] _targets;

    /// <summary>Keeps both arrays without copying them.</summary>
    internal FeasibilityProblem((int Equation, long Coefficient)[][] cells, long[] targets) =>
        (_cells, _targets) = (cells, targets);

    internal int CellCount => _cells.Length;

    internal ReadOnlySpan<long> Targets => _targets;

    internal ReadOnlySpan<(int Equation, long Coefficient)> Cell(int cell) => _cells[cell];

    /// <summary>Keeps every equation and only some of the cells. The other cells are then zero.</summary>
    internal FeasibilityProblem Restrict(ReadOnlySpan<int> cells, long[] targets)
    {
        var kept = new (int, long)[cells.Length][];
        for (var i = 0; i < kept.Length; i++)
            kept[i] = _cells[cells[i]];
        return new FeasibilityProblem(kept, targets);
    }
}
