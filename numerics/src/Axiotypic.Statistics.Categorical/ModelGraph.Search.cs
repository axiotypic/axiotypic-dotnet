// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

public sealed partial class ModelGraph
{
    // Bron and Kerbosch, algorithm 457, https://doi.org/10.1145/362342.362367.
    // Store pending branches explicitly. Even a model with only pairs can induce a very large clique.
    private List<BigInteger> FindCliques(int maxSearchNodes)
    {
        var cliques = new List<BigInteger>();
        var stack = new Stack<(BigInteger Clique, BigInteger Candidates, BigInteger Excluded, BigInteger Branches)>();
        var visited = 0;
        Visit(0, _all, 0);
        while (stack.TryPop(out var frame))
        {
            var (clique, candidates, excluded, branches) = frame;
            var i = First(branches);
            var vertex = Bit(i);
            candidates ^= vertex;
            branches ^= vertex;
            if (!branches.IsZero)
                stack.Push((clique, candidates, excluded | vertex, branches));
            Visit(clique | vertex, candidates & _neighbors[i], excluded & _neighbors[i]);
        }

        return cliques;

        void Visit(BigInteger clique, BigInteger candidates, BigInteger excluded)
        {
            if (visited++ == maxSearchNodes)
                throw new ArgumentOutOfRangeException(nameof(maxSearchNodes), maxSearchNodes,
                    "Enumerating the maximal cliques exceeded the search limit.");
            if (candidates.IsZero)
            {
                if (excluded.IsZero)
                    cliques.Add(clique);
                return;
            }

            // Every maximal extension must contain the pivot or one of its nonneighbors.
            var pivot = First(candidates | excluded);
            var branches = candidates & ~_neighbors[pivot];
            if (!branches.IsZero)
                stack.Push((clique, candidates, excluded, branches));
        }
    }

    // Maximum cardinality search, Tarjan and Yannakakis, https://doi.org/10.1137/0213035.
    // Number the vertices backwards, breaking ties by table position.
    private (int[] Order, ImmutableArray<TableAxis> Cycle) FindOrderOrCycle()
    {
        var order = new int[_neighbors.Length];
        var scores = new int[order.Length];
        var selected = BigInteger.Zero;
        for (var k = order.Length - 1; k >= 0; k--)
        {
            var vertex = -1;
            for (var i = 0; i < scores.Length; i++)
            {
                if (scores[i] >= 0 && (vertex < 0 || scores[i] > scores[vertex]))
                    vertex = i;
            }

            var later = _neighbors[vertex] & selected;
            foreach (var i in Members(later))
            {
                // A search prefix is itself a maximum cardinality search on the induced subgraph.
                // Before this step it was chordal, so any chordless cycle must use the new vertex.
                if (!(later & ~(_neighbors[i] | Bit(i))).IsZero)
                    return ([], FindCycle(vertex, selected));
            }

            order[k] = vertex;
            scores[vertex] = -1;
            selected |= Bit(vertex);
            foreach (var i in Members(_neighbors[vertex] & ~selected))
                scores[i]++;
        }

        return (order, []);
    }

    // A chordless cycle through v joins two nonadjacent neighbors of v by a path outside its closed
    // neighborhood. A shortest such path has no chord. Try both endpoints without enumerating paths.
    private ImmutableArray<TableAxis> FindCycle(int v, BigInteger selected)
    {
        var parent = new int[_neighbors.Length];
        var queue = new Queue<int>();
        var neighbors = _neighbors[v] & selected;
        foreach (var start in Members(neighbors))
        {
            var targets = neighbors & ~(_neighbors[start] | Bit(start));
            if (targets.IsZero)
                continue;
            var unseen = selected ^ neighbors;
            queue.Enqueue(start);
            parent[start] = v;
            while (queue.TryDequeue(out var i))
            {
                var ends = _neighbors[i] & targets;
                if (!ends.IsZero)
                {
                    var axes = Spec.Table.Axes;
                    var cycle = ImmutableArray.CreateBuilder<TableAxis>();
                    cycle.Add(axes[v]);
                    cycle.Add(axes[First(ends)]);
                    for (var j = i; j != v; j = parent[j])
                        cycle.Add(axes[j]);
                    return cycle.ToImmutable();
                }

                foreach (var j in Members(_neighbors[i] & unseen))
                {
                    parent[j] = i;
                    queue.Enqueue(j);
                }
                unseen &= ~_neighbors[i];
            }
        }

        throw new InvalidOperationException("A nonchordal graph must contain a chordless cycle.");
    }
}
