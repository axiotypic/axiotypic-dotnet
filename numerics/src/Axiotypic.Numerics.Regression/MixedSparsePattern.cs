// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Regression;

// Symbolic elimination depends on group membership, never the current trial values.
// Each observation contributes a clique, including entries that may be numerically zero.
internal sealed class MixedSparsePattern
{
    private readonly int[] _permuted;
    private readonly int[] _original;
    private readonly int[] _offsets;
    private readonly int[] _rows;

    internal MixedSparsePattern(int groups, int population, int[][] indices, int localWidth)
    {
        Groups = groups;
        var order = checked(groups + population);
        _permuted = new int[order];
        _original = new int[order];
        _offsets = new int[checked(order + 1)];
        var graph = new HashSet<int>[groups];
        for (var j = 0; j < groups; j++)
        {
            graph[j] = [];
        }

        foreach (var row in indices)
        {
            for (var j = 0; j < localWidth; j++)
            {
                for (var k = 0; k < j; k++)
                {
                    graph[row[j]].Add(row[k]);
                    graph[row[k]].Add(row[j]);
                }
            }
        }

        // Minimum degree with deterministic ties. Keep the dense population border
        // last so a shared intercept cannot connect otherwise unrelated groups.
        var queue = new SortedSet<(int Degree, int Index)>();
        for (var j = 0; j < groups; j++)
        {
            queue.Add((graph[j].Count, j));
        }

        var rows = new List<int>();
        for (var j = 0; j < groups; j++)
        {
            var next = queue.Min;
            queue.Remove(next);
            var pivot = next.Index;
            _original[j] = pivot;
            _permuted[pivot] = j;
            rows.Add(pivot);
            rows.AddRange(graph[pivot]);
            for (var k = groups; k < order; k++)
            {
                rows.Add(k);
            }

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

        for (var j = groups; j < order; j++)
        {
            _original[j] = _permuted[j] = j;
            for (var k = j; k < order; k++)
            {
                rows.Add(k);
            }

            _offsets[j + 1] = rows.Count;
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

    internal int Groups { get; }
    internal int Order => _original.Length;
    internal int Count => _rows.Length;
    internal int Original(int column) => _original[column];
    internal int Start(int column) => _offsets[column];
    internal int End(int column) => _offsets[column + 1];
    internal int Row(int entry) => _rows[entry];
    internal int Entry(int i, int j) => Position(_permuted[i], _permuted[j]);

    internal int Position(int i, int j)
    {
        var column = Math.Min(i, j);
        var row = Math.Max(i, j);
        // Each column ends with all remaining population rows in their original order.
        if (row >= Groups)
        {
            return End(column) - (Order - row);
        }

        var first = Start(column);
        return i == j ? first : Array.BinarySearch(_rows, first + 1, End(column) - first - 1, row);
    }
}
