// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>One equation for each margin total: the numbers in the cells that it counts add up to it.</summary>
internal sealed class MarginEquations
{
    private readonly int[] _cells;
    private readonly List<(int Equation, long Coefficient)>[] _coefficients;
    private readonly List<(IReadOnlyList<TableAxis> Axes, int Cell)> _origins = [];
    private readonly List<long> _targets = [];

    // The number of margins is known, so that each list of coefficients gets its final size at once.
    private MarginEquations(int[] cells, int margins)
    {
        _cells = cells;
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

    /// <summary>Gets the axes of each margin as the bits from <see cref="AxisBits"/>.</summary>
    internal static uint[] AxisSets(MarginProblem problem)
    {
        var bits = new Dictionary<string, uint>(StringComparer.Ordinal);
        foreach (var (axis, bit) in problem.Axes.Zip(AxisBits(problem.Axes)))
            bits.Add(axis.Name, bit);
        return [.. problem.Margins.Select(margin => margin.Axes.Aggregate(0u, (set, axis) => set | bits[axis.Name]))];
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
        var axes = spec.Table.Axes;
        var strides = new int[axes.Count];
        var stride = 1;
        for (var i = strides.Length - 1; i >= 0; i--)
        {
            strides[i] = stride;
            stride *= axes[i].LevelCount;
        }

        var equations = new MarginEquations(spec.Sample.ActiveCells.ToArray(), terms.Length);
        var totals = new int[equations._cells.Length];
        foreach (var term in terms)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var i = 0; i < totals.Length; i++)
            {
                // The last axis of the term varies fastest.
                totals[i] = 0;
                foreach (var axis in term.AxisIndices)
                    totals[i] = (totals[i] * axes[axis].LevelCount) + (equations._cells[i] / strides[axis] % axes[axis].LevelCount);
            }

            equations.Add(term.Axes, totals);
            for (var i = 0; i < totals.Length; i++)
                equations._targets[equations._coefficients[i][^1].Equation] += spec.Table.Counts[equations._cells[i]];
        }

        return equations.Complete();
    }

    /// <summary>Uses the given totals, which can contradict each other.</summary>
    /// <param name="problem">The margins.</param>
    /// <param name="cells">The possible cells of the full table.</param>
    /// <param name="sets">The axes of each margin, from <see cref="AxisSets"/>.</param>
    /// <param name="cancellationToken">A token that can stop the work.</param>
    internal static MarginEquations FromMargins(MarginProblem problem, int[] cells, uint[] sets, CancellationToken cancellationToken)
    {
        // Margins over the same axes count the same cells, so only the first of them adds equations.
        var known = new Dictionary<uint, int>();
        foreach (var set in sets)
            known.TryAdd(set, known.Count);
        var equations = new MarginEquations(cells, known.Count);
        var totals = new int[cells.Length];
        var counted = new HashSet<int>();
        var added = 0;
        for (var i = 0; i < sets.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var margin = problem.Margins[i];
            for (var cell = 0; cell < cells.Length; cell++)
                totals[cell] = problem.Locate(i, cells[cell]);

            if (known[sets[i]] == added)
            {
                added++;
                var first = equations._targets.Count;
                equations.Add(margin.Axes, totals);
                for (var row = first; row < equations._targets.Count; row++)
                    equations._targets[row] = margin.Counts[equations._origins[row].Cell];
            }

            // One contradiction settles the answer, so the other margins are not needed.
            if (equations.AddContradiction(margin, totals, known[sets[i]], counted))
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

    // Add an equation for each total that counts at least one possible cell. The totals are the positions for each cell.
    private void Add(IReadOnlyList<TableAxis> axes, int[] totals)
    {
        var equations = new Dictionary<int, int>();
        for (var i = 0; i < totals.Length; i++)
        {
            if (!equations.TryGetValue(totals[i], out var equation))
            {
                equation = _targets.Count;
                equations.Add(totals[i], equation);
                _origins.Add((axes, totals[i]));
                _targets.Add(0);
            }

            _coefficients[i].Add((equation, 1));
        }
    }

    // Look for a total that nothing can satisfy: it differs from an earlier one for the same cells, or it is positive and
    // counts no possible cell. Add the first one that there is.
    private bool AddContradiction(CountTable margin, int[] totals, int place, HashSet<int> counted)
    {
        counted.Clear();
        for (var i = 0; i < totals.Length; i++)
        {
            counted.Add(totals[i]);
            if (margin.Counts[totals[i]] == _targets[_coefficients[i][place].Equation])
                continue;

            for (var j = i; j < totals.Length; j++)
            {
                if (totals[j] == totals[i])
                    _coefficients[j].Add((_targets.Count, 1));
            }

            _origins.Add((margin.Axes, totals[i]));
            _targets.Add(margin.Counts[totals[i]]);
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

    private MarginEquations Complete()
    {
        Problem = new FeasibilityProblem(Array.ConvertAll(_coefficients, list => list.ToArray()), [.. _targets]);
        return this;
    }
}
