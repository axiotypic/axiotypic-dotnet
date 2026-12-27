// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;

namespace Axiotypic.Causal.Plot;

internal static class ArrowRouting
{
    internal static ImmutableArray<DiagramArrow> Route(Dag graph, OpenTrail? trail,
        List<LayeredLayout.Layer> layers, Dictionary<Variable, int> ranks, Dictionary<Variable, DiagramNode> nodes,
        double pageWidth, double em)
    {
        HashSet<(Variable, Variable)> highlighted = [];
        if (trail is not null)
        {
            var path = trail.Variables;
            for (int i = 1; i < path.Count; i++)
            {
                highlighted.Add((path[i - 1], path[i]));
            }
        }

        // Reserve a side lane only across the layers an arrow skips. Disjoint spans can reuse it.
        var lanes = new Dictionary<(Variable, Variable), double>();
        foreach (var from in graph.Variables)
        {
            foreach (var to in graph.Children(from))
            {
                if (ranks[to] > ranks[from] + 1)
                {
                    double middle = (nodes[from].Center.X + nodes[to].Center.X) / 2;
                    lanes.Add((from, to), ReserveLane(layers, ranks[from] + 1, ranks[to], middle, pageWidth, em));
                }
            }
        }

        // Sort ports by the direction the arrow takes. Stable ordering keeps declaration order for ties.
        var starts = new Dictionary<(Variable, Variable), PointD>();
        var tips = new Dictionary<(Variable, Variable), PointD>();
        foreach (var variable in graph.Variables)
        {
            var box = nodes[variable].Bounds;
            var children = graph.Children(variable);
            var parents = graph.Parents(variable);
            int index = 0;
            foreach (var child in children.OrderBy(child => lanes.GetValueOrDefault((variable, child), nodes[child].Center.X)))
            {
                starts.Add((variable, child), new PointD(box.X + box.Width * ++index / (children.Count + 1), box.Bottom));
            }

            index = 0;
            foreach (var parent in parents.OrderBy(parent => lanes.GetValueOrDefault((parent, variable), nodes[parent].Center.X)))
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
                // Turn only in the gaps. A vertical approach leaves the whole arrowhead outside the label.
                var exit = new PointD(start.X, layers[ranks[from]].Bottom + 0.4 * em);
                var entry = new PointD(tip.X, layers[ranks[to]].Top - 0.65 * em);
                ImmutableArray<PointD> points;
                if (lanes.TryGetValue((from, to), out double lane))
                {
                    var first = new PointD(lane, layers[ranks[from] + 1].Top - 0.4 * em);
                    var last = new PointD(lane, layers[ranks[to] - 1].Bottom + 0.4 * em);
                    points = [start, exit, first, last, entry, tip];
                }
                else
                {
                    points = start.X == tip.X ? [start, tip] : [start, exit, entry, tip];
                }

                arrows.Add(new(from, to, points, highlighted.Contains((from, to)) || highlighted.Contains((to, from))));
            }
        }

        return arrows.DrainToImmutable();
    }

    private static double ReserveLane(List<LayeredLayout.Layer> layers, int start, int end, double middle,
        double pageWidth, double em)
    {
        double left = pageWidth;
        double right = 0;
        for (int i = start; i < end; i++)
        {
            left = Math.Min(left, layers[i].Left - em);
            right = Math.Max(right, layers[i].Right + em);
        }

        double margin = em / 4;
        double tolerance = LayeredLayout.FitTolerance(em);
        bool fitsLeft = left >= margin - tolerance;
        bool fitsRight = right <= pageWidth - margin + tolerance;
        if (!fitsLeft && !fitsRight)
        {
            throw new InvalidOperationException("The page is too narrow to route an arrow around the intervening layers.");
        }

        bool useLeft = fitsLeft && (!fitsRight || middle - left <= right - middle);
        for (int i = start; i < end; i++)
        {
            if (useLeft)
            {
                layers[i].Left = left;
            }
            else
            {
                layers[i].Right = right;
            }
        }

        return useLeft ? left : right;
    }
}
