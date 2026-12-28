// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

public sealed partial class Dag
{
    // Each parent precedes its children, so one pass closes the marked set under descent.
    internal void MarkDescendants(bool[] marked)
    {
        foreach (var variable in TopologicalOrder)
        {
            if (marked[variable.Index])
            {
                foreach (var child in Children(variable))
                {
                    marked[child.Index] = true;
                }
            }
        }
    }

    // An ordinary separation search may find a shorter path without a collider, even when a second
    // explanation exists. For a marked collider, look for two disjoint routes into its arrowheads.
    // Disjointness rules out a detour that leaves a path and returns to the very same variable.
    // When asked to mark all inputs that can open a path, test each candidate collider once.
    // Otherwise stop at the first witness.
    internal OpenTrail? FindColliderTrail(DagVariable first, DagVariable second, IReadOnlyList<DagVariable> given,
        bool[]? activators = null)
    {
        var marked = MarkAncestors(first, second, given);
        var size = checked(2 * Variables.Count);
        var usedBy = new int[size];
        var previous = new int[size];
        var next = new int[Variables.Count];
        Queue<int> queue = new();

        OpenTrail? witness = null;
        foreach (var collider in Variables)
        {
            if (collider == first || collider == second || marked[collider.Index] is null
                || Parents(collider).Count(parent => marked[parent.Index] != parent) < 2)
            {
                continue;
            }

            Array.Fill(usedBy, -1);
            if (Connect(first, collider) && Connect(second, collider))
            {
                witness ??= Trace(collider);
                if (activators is null)
                {
                    return witness;
                }

                activators[collider.Index] = true;
            }
        }

        if (activators is not null && witness is not null)
        {
            // Any conditioned descendant of one of these colliders can open its path.
            MarkDescendants(activators);
        }

        return witness;

        OpenTrail Trace(DagVariable collider)
        {
            List<DagVariable> path = [.. Route(first, collider), collider, .. Route(second, collider).Reverse()];
            List<DagVariable> colliders = [];
            for (var i = 1; i < path.Count - 1; i++)
            {
                var parents = Parents(path[i]);
                if (parents.Contains(path[i - 1]) && parents.Contains(path[i + 1]))
                {
                    colliders.Add(path[i]);
                }
            }

            return new([.. path], [.. colliders], marked);
        }

        IEnumerable<DagVariable> Route(DagVariable start, DagVariable end)
        {
            for (var node = start; node != end; node = Variables[next[node.Index]])
            {
                yield return node;
            }
        }

        // Split each vertex into an entrance and exit joined by a unit-capacity edge. The second
        // augmenting path can reroute the first via reverse edges (Ford and Fulkerson, 1956,
        // https://doi.org/10.4153/CJM-1956-045-5). No flow network needs to be materialized.
        bool Connect(DagVariable source, DagVariable target)
        {
            var start = 2 * source.Index;
            var end = 2 * target.Index;
            Array.Fill(previous, -1);
            previous[start] = start;
            queue.Clear();
            queue.Enqueue(start);
            while (queue.TryDequeue(out var current) && previous[end] < 0)
            {
                if (usedBy[current] >= 0)
                {
                    Visit(usedBy[current]);
                }

                if (current % 2 == 0)
                {
                    Visit(current + 1);
                    continue;
                }

                // On the way to an opened collider we may go up to an unconditioned parent.
                // Following an arrow down is possible only into a marked node: a later turn
                // back up requires an opened collider, and all its ancestors are marked too.
                var node = Variables[current / 2];
                foreach (var parent in Parents(node))
                {
                    if (parent != target && marked[parent.Index] != parent)
                    {
                        Visit(2 * parent.Index);
                    }
                }

                if (marked[node.Index] != node)
                {
                    foreach (var child in Children(node))
                    {
                        if (marked[child.Index] is not null)
                        {
                            Visit(2 * child.Index);
                        }
                    }
                }

                void Visit(int to)
                {
                    if (previous[to] < 0 && usedBy[to] != current && to != 2 * first.Index && to != 2 * second.Index)
                    {
                        previous[to] = current;
                        queue.Enqueue(to);
                    }
                }
            }

            if (previous[end] < 0)
            {
                return false;
            }

            for (var to = end; to != start; to = previous[to])
            {
                var from = previous[to];
                if (from % 2 != 0 && from / 2 != to / 2)
                {
                    next[from / 2] = to / 2;
                }

                if (source == first)
                {
                    usedBy[to] = from;
                }
            }

            return true;
        }
    }
}
