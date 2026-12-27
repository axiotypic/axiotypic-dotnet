// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Text;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Text;
using Axiotypic.Typography;

namespace Axiotypic.Causal.Plot;

internal static class DiagramDrawing
{
    internal static Picture Draw(SizeD size, ImmutableArray<DiagramNode> nodes, Dictionary<Variable, TextLine> lines,
        ImmutableArray<DiagramArrow> arrows, double em)
    {
        var page = new PictureBuilder(size);
        var ink = new Rgba32(25, 46, 65, 255);
        var normal = new Pen(new Rgba32(67, 88, 105, 255), 0.1 * em) { Join = LineJoin.Round };
        var accent = new Pen(new Rgba32(0, 102, 105, 255), 0.2 * em) { Join = LineJoin.Round };
        var solid = new Pen(ink, 0.1 * em) { Join = LineJoin.Round };
        var dashed = new Pen(ink, solid.Width) { Join = LineJoin.Round, Dashes = [0.38 * em, 0.24 * em] };

        foreach (var arrow in arrows)
        {
            var pen = arrow.IsHighlighted ? accent : normal;
            var tip = arrow.Points[^1];
            double halfWidth = arrow.IsHighlighted ? 0.35 * em : 0.27 * em;
            double baseY = tip.Y - 0.55 * em;
            var head = new PathBuilder();
            head.MoveTo(tip);
            head.LineTo(new PointD(tip.X - halfWidth, baseY));
            head.LineTo(new PointD(tip.X + halfWidth, baseY));
            head.Close();

            // Stop the shaft inside the triangle so a thick stroke cannot blunt the tip.
            var shaft = arrow.Points.ToArray();
            shaft[^1] = new PointD(tip.X, tip.Y - 0.3 * em);
            page.DrawPolyline(shaft, pen);
            page.FillPath(head.Build(), pen.Color);
        }

        foreach (var node in nodes)
        {
            var box = node.Bounds;
            var outline = new PathBuilder();
            outline.MoveTo(new PointD(box.X, box.Y));
            outline.LineTo(new PointD(box.Right, box.Y));
            outline.LineTo(new PointD(box.Right, box.Bottom));
            outline.LineTo(new PointD(box.X, box.Bottom));
            outline.Close();
            page.FillRectangle(box, new Rgba32(246, 249, 251, 255));
            page.DrawPath(outline.Build(), node.Variable.IsLatent ? dashed : solid);

            var line = lines[node.Variable];
            var text = LayeredLayout.Measure(line);
            var baseline = new PointD(node.Center.X - text.X - text.Width / 2, node.Center.Y - text.Y - text.Height / 2);
            page.DrawText(line, baseline, ink);
        }

        return page.Build();
    }

    internal static string Describe(Dag graph, ImmutableArray<DiagramNode> nodes, ImmutableArray<DiagramArrow> arrows, OpenTrail? trail)
    {
        var text = new StringBuilder("Variables\n");
        foreach (var node in nodes)
        {
            text.Append(node.Variable.Id);
            if (node.Label != node.Variable.Id)
            {
                text.Append(" (").Append(node.Label).Append(')');
            }

            text.Append(node.Variable.IsLatent ? " [latent]\n" : " [observed]\n");
        }

        text.Append("Arrows\n");
        foreach (var arrow in arrows)
        {
            text.Append(arrow.From.Id).Append(" -> ").Append(arrow.To.Id).Append('\n');
        }

        if (trail is not null)
        {
            text.Append("Highlighted trail\n").Append(trail.Variables[0].Id);
            for (int i = 1; i < trail.Variables.Count; i++)
            {
                var previous = trail.Variables[i - 1];
                var next = trail.Variables[i];
                bool forward = graph.Children(previous).Contains(next);
                text.Append(forward ? " -> " : " <- ").Append(next.Id);
            }

            text.Append('\n');
        }

        return text.ToString();
    }
}
