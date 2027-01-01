// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Groups positions that refer to the same cell before computing a sum or its variance.</summary>
internal readonly ref struct CellWeights
{
    private readonly int[]? _positions;

    // For functions of observed counts, cells with zero counts contribute neither a value nor a variance.
    internal CellWeights(ReadOnlySpan<int> cells, ReadOnlySpan<long> counts = default)
    {
        // A list in table order with no exclusions needs no index.
        if (InOrder(cells, counts))
        {
            Cells = cells;
            return;
        }

        var indices = new Dictionary<int, int>();
        _positions = new int[cells.Length];
        for (var i = 0; i < cells.Length; i++)
        {
            var cell = cells[i];
            if (!counts.IsEmpty && counts[cell] == 0)
            {
                _positions[i] = -1;
                continue;
            }

            if (!indices.TryGetValue(cell, out var index))
            {
                index = indices.Count;
                indices.Add(cell, index);
            }
            _positions[i] = index;
        }

        var distinct = new int[indices.Count];
        foreach (var (cell, index) in indices)
            distinct[index] = cell;
        Cells = distinct;
    }

    private static bool InOrder(ReadOnlySpan<int> cells, ReadOnlySpan<long> counts)
    {
        for (var i = 0; i < cells.Length; i++)
        {
            if ((i > 0 && cells[i - 1] >= cells[i]) || (!counts.IsEmpty && counts[cells[i]] == 0))
                return false;
        }

        return true;
    }

    internal ReadOnlySpan<int> Cells { get; }

    // A repeated cell cancels before it can set the rounding scale for any other cell.
    internal void Sum(ReadOnlySpan<double> weights, Span<DoubleDouble> sums)
    {
        if (_positions is null)
        {
            for (var i = 0; i < weights.Length; i++)
                sums[i] = weights[i];
            return;
        }

        sums.Clear();
        for (var i = 0; i < weights.Length; i++)
        {
            if (_positions[i] >= 0)
                sums[_positions[i]] += weights[i];
        }
    }
}
