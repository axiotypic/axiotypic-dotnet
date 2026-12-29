// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

// Symbolic elimination depends on group membership, never the current trial values.
// Each observation contributes a clique, including entries that may be numerically zero.
internal sealed class MixedSparsePattern
{
    private readonly int[] _permuted;
    private readonly int[] _original;
    private readonly int[] _offsets;
    private readonly int[] _rows;

    internal MixedSparsePattern(int order, int[][] indices)
    {
        _permuted = new int[order];
        _original = new int[order];
        _offsets = new int[checked(order + 1)];
        var graph = new HashSet<int>[order];
        for (var j = 0; j < order; j++)
        {
            graph[j] = [];
        }

        foreach (var row in indices)
        {
            for (var j = 0; j < row.Length; j++)
            {
                for (var k = 0; k < j; k++)
                {
                    graph[row[j]].Add(row[k]);
                    graph[row[k]].Add(row[j]);
                }
            }
        }

        // Minimum degree with deterministic ties.
        var queue = new SortedSet<(int Degree, int Index)>();
        for (var j = 0; j < order; j++)
        {
            queue.Add((graph[j].Count, j));
        }

        var rows = new List<int>();
        for (var j = 0; j < order; j++)
        {
            var next = queue.Min;
            if (next.Degree == order - j - 1)
            {
                // The remaining coordinates are all neighbors, so eliminating one adds no entry and the ties leave them
                // in order of index. Crossed groups soon get here, and updating their graph would take cubic time.
                var rest = queue.Select(item => item.Index).ToArray();
                for (var k = 0; k < rest.Length; k++)
                {
                    _original[j + k] = rest[k];
                    _permuted[rest[k]] = j + k;
                    rows.AddRange(rest.AsSpan(k));
                    _offsets[j + k + 1] = rows.Count;
                }

                break;
            }

            queue.Remove(next);
            var pivot = next.Index;
            _original[j] = pivot;
            _permuted[pivot] = j;
            rows.Add(pivot);
            rows.AddRange(graph[pivot]);
            _offsets[j + 1] = rows.Count;
            foreach (var neighbor in graph[pivot])
            {
                var adjacent = graph[neighbor];
                queue.Remove((adjacent.Count, neighbor));
                adjacent.Remove(pivot);
                foreach (var other in graph[pivot])
                {
                    if (neighbor != other)
                    {
                        adjacent.Add(other);
                    }
                }

                queue.Add((adjacent.Count, neighbor));
            }
        }

        _rows = rows.ToArray();
        for (var i = 0; i < _rows.Length; i++)
        {
            _rows[i] = _permuted[_rows[i]];
        }

        for (var j = 0; j < order; j++)
        {
            Array.Sort(_rows, Start(j), End(j) - Start(j));
        }
    }

    internal int Order => _original.Length;
    internal int Count => _rows.Length;
    internal int Original(int column) => _original[column];
    internal int Start(int column) => _offsets[column];
    internal int End(int column) => _offsets[column + 1];
    internal int Row(int entry) => _rows[entry];
    internal int Entry(int i, int j) => Position(_permuted[i], _permuted[j]);

    // Finds the rows from an entry to the end of its column in the column that the entry's row names. Elimination
    // made them neighbors, so that column holds all of them, in the same order. With fill, the next one is usually
    // adjacent, and a search from there is needed only for a gap.
    internal ReadOnlySpan<int> Locate(int entry, int end, int[] buffer)
    {
        var positions = buffer.AsSpan(0, end - entry);
        var next = Start(_rows[entry]);
        var last = End(_rows[entry]);
        for (var k = 0; k < positions.Length; k++)
        {
            var row = _rows[entry + k];
            if (_rows[next] != row)
            {
                next = Array.BinarySearch(_rows, next + 1, last - next - 1, row);
            }

            positions[k] = next++;
        }

        return positions;
    }

    private int Position(int i, int j)
    {
        var column = Math.Min(i, j);
        var row = Math.Max(i, j);
        var first = Start(column);
        return i == j ? first : Array.BinarySearch(_rows, first + 1, End(column) - first - 1, row);
    }
}
