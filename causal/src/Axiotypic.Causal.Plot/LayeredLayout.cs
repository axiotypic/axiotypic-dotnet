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

        // Short arrows are easier to follow, but a pin or a small page can need every variable in its highest layer.
        var highest = LayerAssignment.Highest(graph);
        var plan = LayerPlan.Create(layout, LayerAssignment.Shorten(graph, highest), widths, height, page, em);
        if (plan.Problem is not null)
        {
            plan = LayerPlan.Create(layout, highest, widths, height, page, em);
        }

        if (plan.Problem is not null)
        {
            throw new InvalidOperationException(plan.Problem);
        }

        var placed = graph.Variables.ToDictionary(variable => variable, variable => new DiagramNode(
            variable, lines[variable].Text, plan.Center(variable), new SizeD(widths[variable], height), view));
        ImmutableArray<DiagramNode> nodes = [.. graph.Variables.Select(variable => placed[variable])];
        // Route the full graph so hidden arrows still reserve their ports and lanes.
        var arrows = ArrowRouting.Route(graph, view.Path, plan, placed, em);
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
}
