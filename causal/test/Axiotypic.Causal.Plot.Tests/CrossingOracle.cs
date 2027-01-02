// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Causal.Plot;

/// <summary>Counts crossings from the drawn routes and finds the fewest possible. It shares no code with the layout.</summary>
internal static class CrossingOracle
{
    /// <summary>Builds every graph whose arrows all point from an earlier variable to a later one.</summary>
    internal static IEnumerable<Dag> OrderedGraphs(int count)
    {
        for (int mask = 0; mask < 1 << (count * (count - 1) / 2); mask++)
        {
            var builder = new DagBuilder();
            DagVariable[] variables = [.. Enumerable.Range(0, count).Select(i => builder.AddObservedVariable(((char)('A' + i)).ToString()))];
            int bit = 1;
            for (int i = 0; i < count; i++)
            {
                for (int j = i + 1; j < count; j++, bit <<= 1)
                {
                    if ((mask & bit) != 0)
                    {
                        builder.AddArrow(variables[i], variables[j]);
                    }
                }
            }

            yield return builder.Build();
        }
    }

    /// <summary>Counts the points where two arrows meet. Arrows never share a point, not even at a variable.</summary>
    internal static int Count(DiagramLayout view)
    {
        DiagramArrow[] arrows = [.. view.Arrows, .. view.HiddenArrows];
        int count = 0;
        for (int i = 0; i < arrows.Length; i++)
        {
            for (int j = i + 1; j < arrows.Length; j++)
            {
                count += Count(arrows[i], arrows[j]);
            }
        }

        return count;
    }

    private static int Count(DiagramArrow first, DiagramArrow second)
    {
        int count = 0;
        for (int i = 1; i < first.Points.Length; i++)
        {
            for (int j = 1; j < second.Points.Length; j++)
            {
                count += Meet(first.Points[i - 1], first.Points[i], second.Points[j - 1], second.Points[j]) ? 1 : 0;
            }
        }

        return count;
    }

    // Each segment includes its first end and leaves out its last, so a crossing at a bend counts once.
    private static bool Meet(PointD a, PointD b, PointD c, PointD d)
    {
        double rx = b.X - a.X, ry = b.Y - a.Y, sx = d.X - c.X, sy = d.Y - c.Y;
        double cross = rx * sy - ry * sx;
        double qx = c.X - a.X, qy = c.Y - a.Y;
        if (cross == 0)
        {
            // Parallel lines meet only if one runs along the other.
            return qx * ry - qy * rx == 0 && Math.Max(a.Y, c.Y) < Math.Min(b.Y, d.Y);
        }

        double t = (qx * sy - qy * sx) / cross;
        double u = (qx * ry - qy * rx) / cross;
        return t >= 0 && t < 1 && u >= 0 && u < 1;
    }

    /// <summary>Tries every order of the variables and skipping arrows in each layer of the view.</summary>
    internal static int Fewest(Dag graph, DiagramLayout view)
    {
        double[] levels = [.. view.Nodes.Select(node => node.Center.Y).Distinct().Order()];
        var rank = view.Nodes.ToDictionary(node => node.Variable, node => Array.IndexOf(levels, node.Center.Y));
        var layers = levels.Select(_ => new List<object>()).ToArray();
        foreach (var variable in graph.Variables)
        {
            layers[rank[variable]].Add(variable);
        }

        // Each arrow takes one step between layers, from a variable or its own place in the layer.
        var steps = levels.Select(_ => new List<(int From, int To)>()).ToArray();
        foreach (var from in graph.Variables)
        {
            foreach (var to in graph.Children(from))
            {
                int start = layers[rank[from]].IndexOf(from);
                for (int layer = rank[from] + 1; layer < rank[to]; layer++)
                {
                    layers[layer].Add((from, to));
                    steps[layer - 1].Add((start, layers[layer].Count - 1));
                    start = layers[layer].Count - 1;
                }

                steps[rank[to] - 1].Add((start, layers[rank[to]].IndexOf(to)));
            }
        }

        // The best total for a layer depends only on the order of the layer above it.
        List<(int[] Order, int Total)> above = [.. Orders(layers[0].Count).Select(order => (order, 0))];
        for (int layer = 1; layer < layers.Length; layer++)
        {
            var arrows = steps[layer - 1];
            above = [.. Orders(layers[layer].Count).Select(order =>
                (order, above.Min(previous => previous.Total + Crossings(arrows, previous.Order, order))))];
        }

        return above.Min(item => item.Total);
    }

    private static int Crossings(List<(int From, int To)> arrows, int[] above, int[] below)
    {
        int count = 0;
        for (int i = 0; i < arrows.Count; i++)
        {
            for (int j = i + 1; j < arrows.Count; j++)
            {
                count += (above[arrows[i].From] - above[arrows[j].From]) * (below[arrows[i].To] - below[arrows[j].To]) < 0 ? 1 : 0;
            }
        }

        return count;
    }

    // Gives the place of each item, for every order of the items.
    private static IEnumerable<int[]> Orders(int count)
    {
        if (count == 0)
        {
            return [[]];
        }

        return Orders(count - 1).SelectMany(order => Enumerable.Range(0, count)
            .Select(place => order.Select(other => other < place ? other : other + 1).Append(place).ToArray()));
    }
}
