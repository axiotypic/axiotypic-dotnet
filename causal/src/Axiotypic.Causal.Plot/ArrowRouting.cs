// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;

namespace Axiotypic.Causal.Plot;

internal static class ArrowRouting
{
    internal static ImmutableArray<DiagramArrow> Route(Dag graph, IReadOnlyList<DagVariable> path, LayerPlan plan,
        DiagramDirection direction, double em)
    {
        HashSet<(DagVariable, DagVariable)> highlighted = [];
        for (int i = 1; i < path.Count; i++)
        {
            highlighted.Add((path[i - 1], path[i]));
        }

        // Give the ports the same order as the places that the arrows go to, so that two arrows cannot cross on the way.
        var starts = new Dictionary<(DagVariable, DagVariable), PointD>();
        var tips = new Dictionary<(DagVariable, DagVariable), PointD>();
        foreach (var variable in graph.Variables)
        {
            var box = plan.Outline(variable);
            var children = graph.Children(variable);
            var parents = graph.Parents(variable);
            int index = 0;
            foreach (var child in children.OrderBy(child => plan.FirstPlace(variable, child)))
            {
                starts.Add((variable, child), new PointD(box.X + box.Width * ++index / (children.Count + 1), box.Bottom));
            }

            index = 0;
            foreach (var parent in parents.OrderBy(parent => plan.LastPlace(parent, variable)))
            {
                tips.Add((parent, variable), new PointD(box.X + box.Width * ++index / (parents.Count + 1), box.Y));
            }
        }

        var arrows = ImmutableArray.CreateBuilder<DiagramArrow>();
        foreach (var from in graph.Variables)
        {
            foreach (var to in graph.Children(from))
            {
                var start = starts[(from, to)];
                var tip = tips[(from, to)];
                // Turn only in the gaps, and at the same heights as every other arrow there. The lines between the turns then
                // cross only if their order changes. A vertical approach leaves the whole arrowhead outside the label.
                List<PointD> points = [start, new(start.X, Below(plan.LayerOf(from)))];
                foreach (var (layer, x) in plan.Steps(from, to))
                {
                    if (points.Count > 2 && points[^1].X == x)
                    {
                        points.RemoveAt(points.Count - 1);
                    }
                    else
                    {
                        points.Add(new(x, Above(layer)));
                    }

                    points.Add(new(x, Below(layer)));
                }

                points.Add(new(tip.X, Above(plan.LayerOf(to))));
                points.Add(tip);
                if (points.Count == 4 && start.X == tip.X)
                {
                    points = [start, tip];
                }

                arrows.Add(new(from, to, [.. points.Select(point => direction.Turn(point))],
                    highlighted.Contains((from, to)) || highlighted.Contains((to, from))));
            }
        }

        return arrows.DrainToImmutable();

        double Below(Layer layer) => layer.Bottom + 0.4 * em;
        double Above(Layer layer) => layer.Top - 0.65 * em;
    }
}
