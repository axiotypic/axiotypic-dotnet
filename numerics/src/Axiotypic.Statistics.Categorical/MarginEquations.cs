// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>One equation for each margin total: the numbers in the cells that it counts add up to it.</summary>
internal sealed class MarginEquations
{
    private readonly int[] _cells;
    private readonly int[] _levels;
    private readonly int[] _strides;
    private readonly List<(int Equation, long Coefficient)>[] _coefficients;
    private readonly List<(IReadOnlyList<TableAxis> Axes, int Cell)> _origins = [];
    private readonly List<long> _targets = [];

    private MarginEquations(IReadOnlyList<TableAxis> axes, int[] cells)
    {
        _cells = cells;
        _levels = [.. axes.Select(axis => axis.LevelCount)];
        _strides = new int[_levels.Length];
        var stride = 1;
        for (var i = _levels.Length - 1; i >= 0; i--)
        {
            _strides[i] = stride;
            stride *= _levels[i];
        }

        _coefficients = new List<(int, long)>[cells.Length];
        for (var i = 0; i < cells.Length; i++)
            _coefficients[i] = [];
        Problem = null!;
    }

    internal FeasibilityProblem Problem { get; private set; }

    /// <summary>Uses the largest terms of a model. Their totals determine those of every smaller term.</summary>
    internal static MarginEquations FromModel(LogLinearSpec spec, CancellationToken cancellationToken)
    {
        var equations = new MarginEquations(spec.Table.Axes, spec.Sample.ActiveCells.ToArray());
        // An axis with one level does not divide a margin. At most 30 others fit in an array.
        var bits = new Dictionary<int, uint>();
        for (var i = 0; i < spec.Table.Axes.Count; i++)
        {
            if (spec.Table.Axes[i].LevelCount > 1)
                bits.Add(i, 1u << bits.Count);
        }

        // The terms include every part of each term, so a smaller term has a larger one with exactly one more axis.
        var terms = spec.Terms.Where(term => term.ColumnCount > 0).ToArray();
        var sets = Array.ConvertAll(terms, term => term.AxisIndices.Aggregate(0u, (set, axis) => set | bits[axis]));
        var smaller = new HashSet<uint>();
        for (var i = 0; i < terms.Length; i++)
        {
            foreach (var axis in terms[i].AxisIndices)
                smaller.Add(sets[i] & ~bits[axis]);
        }

        for (var i = 0; i < terms.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (smaller.Contains(sets[i]))
                continue;

            var rows = equations.Add(terms[i].Axes, [.. terms[i].AxisIndices]);
            for (var cell = 0; cell < rows.Length; cell++)
                equations._targets[rows[cell]] += spec.Table.Counts[equations._cells[cell]];
        }

        return equations.Complete();
    }

    /// <summary>Uses the given totals, which can contradict each other.</summary>
    /// <param name="axes">The axes of the full table.</param>
    /// <param name="cells">The possible cells of the full table.</param>
    /// <param name="margins">The tables of totals.</param>
    /// <param name="positions">The positions of the axes of each margin among <paramref name="axes"/>.</param>
    /// <param name="cancellationToken">A token that can stop the work.</param>
    internal static MarginEquations FromMargins(TableAxis[] axes, int[] cells, CountTable[] margins, int[][] positions,
        CancellationToken cancellationToken)
    {
        var equations = new MarginEquations(axes, cells);
        for (var i = 0; i < margins.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var margin = margins[i];
            var first = equations._targets.Count;
            equations.Add(margin.Axes, positions[i]);
            var counted = new HashSet<int>();
            for (var row = first; row < equations._targets.Count; row++)
            {
                var cell = equations._origins[row].Cell;
                equations._targets[row] = margin.Counts[cell];
                counted.Add(cell);
            }

            // A positive total that counts no possible cell is an equation that nothing can satisfy.
            for (var cell = 0; cell < margin.Counts.Length; cell++)
            {
                if (margin.Counts[cell] == 0 || counted.Contains(cell))
                    continue;
                equations._origins.Add((margin.Axes, cell));
                equations._targets.Add(margin.Counts[cell]);
            }
        }

        return equations.Complete();
    }

    /// <summary>Gets the totals with a weight other than zero, after removing a common factor from the weights.</summary>
    internal MarginWeight[] Describe(BigInteger[] weights)
    {
        var divisor = weights.Aggregate(BigInteger.Zero, BigInteger.GreatestCommonDivisor);
        var described = new List<MarginWeight>();
        for (var i = 0; i < weights.Length; i++)
        {
            if (weights[i].IsZero)
                continue;
            var (axes, cell) = _origins[i];
            described.Add(new MarginWeight(axes, cell, _targets[i], weights[i] / divisor));
        }

        return [.. described];
    }

    // Add an equation for each total that counts at least one possible cell. Return the equation for each cell.
    private int[] Add(IReadOnlyList<TableAxis> axes, int[] positions)
    {
        var equations = new Dictionary<int, int>();
        var result = new int[_cells.Length];
        for (var i = 0; i < _cells.Length; i++)
        {
            var key = 0;
            foreach (var axis in positions)
                key = (key * _levels[axis]) + (_cells[i] / _strides[axis] % _levels[axis]);
            if (!equations.TryGetValue(key, out var equation))
            {
                equation = _targets.Count;
                equations.Add(key, equation);
                _origins.Add((axes, key));
                _targets.Add(0);
            }

            _coefficients[i].Add((equation, 1));
            result[i] = equation;
        }

        return result;
    }

    private MarginEquations Complete()
    {
        Problem = new FeasibilityProblem(Array.ConvertAll(_coefficients, list => list.ToArray()), [.. _targets]);
        return this;
    }
}
