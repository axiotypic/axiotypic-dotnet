// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;
using Axiotypic.Typography;

namespace Axiotypic.Causal.Plot;

internal static class LayeredLayout
{
    // Computing node edges and arrow lanes from centers can lose a few digits near a boundary.
    // Allow a trillionth of an em so the tolerance stays small compared with the gaps on any page.
    internal static double FitTolerance(double em) => 1e-12 * em;

    internal static DiagramLayout Draw(DagLayout layout, ImmutableDictionary<DagVariable, string> labels,
        DiagramView view, SizeD page, TextStyle style)
    {
        var graph = layout.Graph;
        var lines = new Dictionary<DagVariable, TextLine>();
        var widths = new Dictionary<DagVariable, double>();
        double em = style.Size;
        double height = 0;
        foreach (var variable in graph.Variables)
        {
            var line = TextLayout.SingleLine(labels.GetValueOrDefault(variable, variable.Id), style);
            lines.Add(variable, line);
            var box = Measure(line);
            // Leave room for distinct arrowheads even on a short label with many parents.
            int degree = Math.Max(graph.Parents(variable).Count, graph.Children(variable).Count);
            double ports = Math.Max(3, (degree + 1) * 0.8) * em;
            widths.Add(variable, Math.Max(ports, box.Width + 1.8 * em));
            height = Math.Max(height, box.Height + em);
        }

        var ranks = new Dictionary<DagVariable, int>();
        List<Layer> layers = [];
        foreach (var variable in graph.TopologicalOrder)
        {
            int rank = 0;
            foreach (var parent in graph.Parents(variable))
            {
                rank = Math.Max(rank, ranks[parent] + 1);
            }

            ranks.Add(variable, rank);
            if (rank == layers.Count)
            {
                layers.Add(new Layer());
            }
        }

        // The topological order determines the rank, never the left-to-right order.
        foreach (var variable in graph.Variables)
        {
            var layer = layers[ranks[variable]];
            if (layout.Pins.TryGetValue(variable, out var pin))
            {
                layer.Fixed.Add(new(variable, lines[variable].Text, pin, new SizeD(widths[variable], height), view));
            }
            else
            {
                layer.Free.Add(variable);
            }
        }

        PlaceLayers(layers, height, page.Height, em);
        var placed = new Dictionary<DagVariable, DiagramNode>();
        foreach (var layer in layers)
        {
            layer.Place(placed, lines, widths, height, page.Width, em, view);
        }

        ImmutableArray<DiagramNode> nodes = [.. graph.Variables.Select(variable => placed[variable])];
        // Route the full graph so hidden arrows still reserve their ports and lanes.
        var arrows = ArrowRouting.Route(graph, view.Path, layers, ranks, placed, page.Width, em);
        ImmutableArray<DiagramArrow> hidden = [];
        if (!view.Hidden.IsEmpty)
        {
            bool IsHidden(DiagramArrow arrow) => view.Hidden.Contains((arrow.From, arrow.To));
            hidden = [.. arrows.Where(IsHidden)];
            arrows = arrows.RemoveAll(IsHidden);
        }

        var picture = DiagramDrawing.Draw(page, nodes, lines, arrows, style, view.Caption);
        var summary = DiagramText.Describe(graph, nodes, arrows, hidden, view);
        return new(picture, nodes, arrows, hidden, view.Caption, summary);
    }

    // Include overhangs and fallback glyphs as well as the advance and the font's line metrics.
    internal static RectD Measure(TextLine line)
    {
        var ink = line.InkBounds.GetValueOrDefault();
        double left = Math.Min(0, ink.Left);
        double top = Math.Min(-line.Ascent, ink.Top);
        return new(left, top, Math.Max(line.Advance, ink.Right) - left, Math.Max(line.Descent, ink.Bottom) - top);
    }

    private static void PlaceLayers(List<Layer> layers, double height, double pageHeight, double em)
    {
        // Interpolate free layers between the page edges and the nearest fixed layers.
        double step = height + 1.6 * em;
        double margin = height / 2 + em / 4;
        double last = margin - step;
        int previous = -1;
        for (int i = 0; i <= layers.Count; i++)
        {
            bool end = i == layers.Count;
            if (!end && layers[i].Fixed.Count == 0)
            {
                continue;
            }

            double next = end ? pageHeight - margin + step : layers[i].Fixed.Min(node => node.Center.Y);
            double spacing = (next - last) / (i - previous);
            if (spacing < step - FitTolerance(em) && layers.Count > 0)
            {
                throw new InvalidOperationException(previous < 0 && end
                    ? "The page is too short for all layers and their arrows."
                    : "Pinned layers overlap or leave too little room for nodes and arrows on this page.");
            }

            for (int j = previous + 1; j < i; j++)
            {
                double y = last + spacing * (j - previous);
                layers[j].Top = y - height / 2;
                layers[j].Bottom = y + height / 2;
            }

            if (!end)
            {
                last = layers[i].Fixed.Max(node => node.Center.Y);
                layers[i].Top = next - height / 2;
                layers[i].Bottom = last + height / 2;
                previous = i;
            }
        }
    }

    internal sealed class Layer
    {
        internal List<DagVariable> Free { get; } = [];
        internal List<DiagramNode> Fixed { get; } = [];
        internal double Top { get; set; }
        internal double Bottom { get; set; }
        internal double Left { get; set; } = double.PositiveInfinity;
        internal double Right { get; set; } = double.NegativeInfinity;

        internal void Place(Dictionary<DagVariable, DiagramNode> placed, Dictionary<DagVariable, TextLine> lines,
            Dictionary<DagVariable, double> widths, double height, double pageWidth, double em, DiagramView view)
        {
            double edge = em / 4;
            double tolerance = FitTolerance(em);
            double x = edge;
            int index = 0;
            foreach (var node in Fixed.OrderBy(node => node.Bounds.X))
            {
                if (node.Bounds.X < edge - tolerance || node.Bounds.Right > pageWidth - edge + tolerance)
                {
                    throw new InvalidOperationException(
                        $"The page cannot contain the pinned node '{DiagramText.Escape(node.Variable.Id)}'.");
                }

                if (node.Bounds.X < Right + em / 8 - tolerance)
                {
                    throw new InvalidOperationException(
                        $"Pinned nodes overlap horizontally in the layer at '{DiagramText.Escape(node.Variable.Id)}'.");
                }

                FillGap(node.Bounds.X - em);
                Add(node);
                x = node.Bounds.Right + em;
            }

            FillGap(pageWidth - edge);
            if (index < Free.Count)
            {
                throw new InvalidOperationException(
                    $"The page is too narrow for '{DiagramText.Escape(Free[index].Id)}' and its neighbors.");
            }

            void FillGap(double end)
            {
                int first = index;
                double used = 0;
                while (index < Free.Count)
                {
                    double width = widths[Free[index]];
                    double total = used + width + (index == first ? 0 : em);
                    if (total > end - x + tolerance)
                    {
                        break;
                    }

                    used = total;
                    index++;
                }

                // Center each run and spread it out on a wide page.
                int gaps = index - first - 1;
                double extra = gaps > 0 ? Math.Min(2 * em, (end - x - used) / (gaps + 1)) : 0;
                double cursor = x + (end - x - used - extra * gaps) / 2;
                for (int i = first; i < index; i++)
                {
                    var variable = Free[i];
                    double width = widths[variable];
                    var center = new PointD(cursor + width / 2, Top + height / 2);
                    Add(new(variable, lines[variable].Text, center, new SizeD(width, height), view));
                    cursor += width + em + extra;
                }
            }

            void Add(DiagramNode node)
            {
                placed.Add(node.Variable, node);
                Left = Math.Min(Left, node.Bounds.X);
                Right = Math.Max(Right, node.Bounds.Right);
            }
        }
    }
}
