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

    // The number of margins is known, so that each list of coefficients gets its final size at once.
    private MarginEquations(IReadOnlyList<TableAxis> axes, int[] cells, int margins)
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
            _coefficients[i] = new List<(int, long)>(margins + 1);
        Problem = null!;
    }

    internal FeasibilityProblem Problem { get; private set; }

    /// <summary>Gets one bit for each axis with several levels, and zero for an axis with one, which divides no total.</summary>
    /// <remarks>At most 30 axes with several levels fit in an array.</remarks>
    internal static uint[] AxisBits(IReadOnlyList<TableAxis> axes)
    {
        var bits = new uint[axes.Count];
        var next = 1u;
        for (var i = 0; i < bits.Length; i++)
        {
            if (axes[i].LevelCount == 1)
                continue;
            bits[i] = next;
            next <<= 1;
        }

        return bits;
    }

    /// <summary>Gets the largest terms of a model. Their totals determine those of every smaller term.</summary>
    internal static TableTerm[] LargestTerms(LogLinearSpec spec)
    {
        // The terms include every part of each term, so a smaller term has a larger one with exactly one more axis.
        var bits = AxisBits(spec.Table.Axes);
        var terms = spec.Terms.Where(term => term.ColumnCount > 0).ToArray();
        var sets = Array.ConvertAll(terms, term => term.AxisIndices.Aggregate(0u, (set, axis) => set | bits[axis]));
        var smaller = new HashSet<uint>();
        for (var i = 0; i < terms.Length; i++)
        {
            foreach (var axis in terms[i].AxisIndices)
                smaller.Add(sets[i] & ~bits[axis]);
        }

        return [.. terms.Where((_, i) => !smaller.Contains(sets[i]))];
    }

    /// <summary>Uses the totals of the counts for each of the given terms.</summary>
    internal static MarginEquations FromModel(LogLinearSpec spec, TableTerm[] terms, CancellationToken cancellationToken)
    {
        var equations = new MarginEquations(spec.Table.Axes, spec.Sample.ActiveCells.ToArray(), terms.Length);
        foreach (var term in terms)
        {
            cancellationToken.ThrowIfCancellationRequested();
            equations.Add(term.Axes, [.. term.AxisIndices]);
            equations.AddCounts(spec.Table.Counts);
        }

        return equations.Complete();
    }

    /// <summary>Uses the given totals, which can contradict each other.</summary>
    /// <param name="axes">The axes of the full table.</param>
    /// <param name="cells">The possible cells of the full table.</param>
    /// <param name="margins">The tables of totals.</param>
    /// <param name="places">The positions of the axes of the full table by name.</param>
    /// <param name="sets">The axes of each margin, as the bits from <see cref="AxisBits"/>.</param>
    /// <param name="cancellationToken">A token that can stop the work.</param>
    internal static MarginEquations FromMargins(TableAxis[] axes, int[] cells, CountTable[] margins,
        Dictionary<string, int> places, uint[] sets, CancellationToken cancellationToken)
    {
        // Margins over the same axes count the same cells, so only the first of them adds equations.
        var known = new Dictionary<uint, int>();
        foreach (var set in sets)
            known.TryAdd(set, known.Count);
        var equations = new MarginEquations(axes, cells, known.Count);
        var counted = new HashSet<int>();
        var added = 0;
        for (var i = 0; i < margins.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var margin = margins[i];
            var positions = new int[BitOperations.PopCount(sets[i])];
            for (int axis = 0, next = 0; axis < margin.Axes.Count; axis++)
            {
                if (margin.Axes[axis].LevelCount > 1)
                    positions[next++] = places[margin.Axes[axis].Name];
            }

            if (known[sets[i]] == added)
            {
                added++;
                var first = equations._targets.Count;
                equations.Add(margin.Axes, positions);
                for (var row = first; row < equations._targets.Count; row++)
                    equations._targets[row] = margin.Counts[equations._origins[row].Cell];
            }

            // One contradiction settles the answer, so the other margins are not needed.
            if (equations.AddContradiction(margin, positions, known[sets[i]], counted))
                break;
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

    // Add an equation for each total that counts at least one possible cell.
    private void Add(IReadOnlyList<TableAxis> axes, int[] positions)
    {
        var equations = new Dictionary<int, int>();
        for (var i = 0; i < _cells.Length; i++)
        {
            var total = IndexOn(_cells[i], positions);
            if (!equations.TryGetValue(total, out var equation))
            {
                equation = _targets.Count;
                equations.Add(total, equation);
                _origins.Add((axes, total));
                _targets.Add(0);
            }

            _coefficients[i].Add((equation, 1));
        }
    }

    // Add the counts of the cells to the totals of the last margin.
    private void AddCounts(ReadOnlySpan<long> counts)
    {
        for (var i = 0; i < _cells.Length; i++)
            _targets[_coefficients[i][^1].Equation] += counts[_cells[i]];
    }

    // Look for a total that nothing can satisfy: it differs from an earlier one for the same cells, or it is positive and
    // counts no possible cell. Add the first one that there is.
    private bool AddContradiction(CountTable margin, int[] positions, int place, HashSet<int> counted)
    {
        counted.Clear();
        for (var i = 0; i < _cells.Length; i++)
        {
            var total = IndexOn(_cells[i], positions);
            counted.Add(total);
            if (margin.Counts[total] == _targets[_coefficients[i][place].Equation])
                continue;

            for (var j = i; j < _cells.Length; j++)
            {
                if (IndexOn(_cells[j], positions) == total)
                    _coefficients[j].Add((_targets.Count, 1));
            }

            _origins.Add((margin.Axes, total));
            _targets.Add(margin.Counts[total]);
            return true;
        }

        for (var total = 0; total < margin.Counts.Length; total++)
        {
            if (margin.Counts[total] == 0 || counted.Contains(total))
                continue;
            _origins.Add((margin.Axes, total));
            _targets.Add(margin.Counts[total]);
            return true;
        }

        return false;
    }

    // Get the position of the total that counts a cell. The last of the axes varies fastest.
    private int IndexOn(int cell, int[] positions)
    {
        var index = 0;
        foreach (var axis in positions)
            index = (index * _levels[axis]) + (cell / _strides[axis] % _levels[axis]);
        return index;
    }

    private MarginEquations Complete()
    {
        Problem = new FeasibilityProblem(Array.ConvertAll(_coefficients, list => list.ToArray()), [.. _targets]);
        return this;
    }
}
