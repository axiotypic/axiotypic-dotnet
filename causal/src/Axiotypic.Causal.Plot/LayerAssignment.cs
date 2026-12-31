// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Plot;

/// <summary>Chooses the layer of each variable, counting down from zero at the top.</summary>
internal static class LayerAssignment
{
    /// <summary>Tries the shortest arrows first. Pins or a small page can need each variable in its highest layer.</summary>
    internal static List<Dictionary<DagVariable, int>> Choices(Dag graph)
    {
        var highest = new Dictionary<DagVariable, int>();
        bool skipsLayer = false;
        foreach (var variable in graph.TopologicalOrder)
        {
            int layer = 0;
            foreach (var parent in graph.Parents(variable))
            {
                // Place each effect just below its lowest cause. An arrow skips a layer only when causes differ in rank.
                int below = highest[parent] + 1;
                skipsLayer |= layer > 0 && below != layer;
                layer = Math.Max(layer, below);
            }

            highest.Add(variable, layer);
        }

        // No flow search can shorten an arrow that spans just one layer.
        if (!skipsLayer)
        {
            return [highest];
        }

        var shortest = Shorten(graph, highest);
        return shortest.All(rank => highest[rank.Key] == rank.Value) ? [highest] : [shortest, highest];
    }

    /// <summary>Moves variables down to make the arrows cross as few layers as possible in total.</summary>
    /// <remarks>
    /// Moving a set of variables down one layer shortens each arrow that leaves the set and lengthens each arrow that
    /// enters it. An arrow between adjacent layers forces its effect to move with its cause. The best such set is a
    /// maximum closure, which a maximum flow finds. Repeating this from the highest layers reaches the shortest total,
    /// and moves nothing that does not help.
    /// </remarks>
    private static Dictionary<DagVariable, int> Shorten(Dag graph, Dictionary<DagVariable, int> highest)
    {
        var ranks = new Dictionary<DagVariable, int>(highest);
        int last = ranks.Values.DefaultIfEmpty().Max();
        while (BestToLower(graph, ranks, last) is { Count: > 0 } moving)
        {
            foreach (var variable in moving)
            {
                ranks[variable]++;
            }
        }

        return ranks;
    }

    private static HashSet<DagVariable> BestToLower(Dag graph, Dictionary<DagVariable, int> ranks, int last)
    {
        // A positive weight is the gain from moving a variable. Flow carries it to the variables that must follow.
        // A variable in the last layer must stay there, so its weight can absorb any flow.
        var weights = graph.Variables.ToDictionary(variable => variable, variable => ranks[variable] == last
            ? int.MinValue
            : graph.Children(variable).Count - graph.Parents(variable).Count);
        var flows = new Dictionary<(DagVariable, DagVariable), int>();
        while (true)
        {
            var previous = new Dictionary<DagVariable, DagVariable?>();
            var queue = new Queue<DagVariable>();
            foreach (var variable in graph.Variables)
            {
                if (weights[variable] > 0)
                {
                    previous.Add(variable, null);
                    queue.Enqueue(variable);
                }
            }

            DagVariable? end = null;
            while (queue.TryDequeue(out var variable))
            {
                if (weights[variable] < 0)
                {
                    end = variable;
                    break;
                }

                foreach (var child in graph.Children(variable))
                {
                    if (ranks[child] == ranks[variable] + 1 && previous.TryAdd(child, variable))
                    {
                        queue.Enqueue(child);
                    }
                }

                foreach (var parent in graph.Parents(variable))
                {
                    if (flows.GetValueOrDefault((parent, variable)) > 0 && previous.TryAdd(parent, variable))
                    {
                        queue.Enqueue(parent);
                    }
                }
            }

            if (end is null)
            {
                return [.. previous.Keys];
            }

            // Send one unit at a time. Each arrow supplies at most one, so the number of rounds stays small.
            weights[end]++;
            var next = end;
            while (previous[next] is { } from)
            {
                if (flows.GetValueOrDefault((next, from)) > 0)
                {
                    flows[(next, from)]--;
                }
                else
                {
                    flows[(from, next)] = flows.GetValueOrDefault((from, next)) + 1;
                }

                next = from;
            }

            weights[next]--;
        }
    }
}
