// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Text;
using Axiotypic.Typography;

namespace Axiotypic.Causal.Plot;

internal static class DiagramDrawing
{
    internal static Picture Draw(SizeD size, ImmutableArray<DiagramNode> nodes, Dictionary<DagVariable, TextLine> lines,
        ImmutableArray<DiagramArrow> arrows, TextStyle style, string? caption)
    {
        double em = style.Size;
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
            page.FillRectangle(box, new Rgba32(246, 249, 251, 255));
            var border = node.Variable.IsLatent ? dashed : solid;
            Outline(page, box, border, 0);
            if (node.IsAdjusted)
            {
                Outline(page, box, border, 0.22 * em);
            }

            var line = lines[node.Variable];
            double y = node.Center.Y;
            if (node.IsTreatment || node.IsOutcome)
            {
                // Use the existing vertical padding. Changing a node's size would move the rest of the graph.
                var role = Fit(node.IsTreatment ? "Treatment" : "Outcome", style, 0.64, box.Width - 0.4 * em, 0.7 * em);
                double gap = 0.04 * em;
                Center(page, role, node.Center.X, y - (LayeredLayout.Measure(line).Height + gap) / 2, accent.Color);
                y += (LayeredLayout.Measure(role).Height + gap) / 2;
            }

            Center(page, line, node.Center.X, y, ink);
        }

        if (caption is not null)
        {
            double top = nodes.Min(node => node.Bounds.Y);
            double bottom = size.Height - nodes.Max(node => node.Bounds.Bottom);
            double space = Math.Max(top, bottom);
            var line = Fit(caption, style, 0.85, size.Width - em, space - 0.3 * em);
            double y = bottom >= top ? size.Height - space / 2 : space / 2;
            Center(page, line, size.Width / 2, y, ink);
        }

        return page.Build();
    }

    private static void Outline(PictureBuilder page, RectD box, Pen pen, double inset)
    {
        var path = new PathBuilder();
        path.MoveTo(new PointD(box.X + inset, box.Y + inset));
        path.LineTo(new PointD(box.Right - inset, box.Y + inset));
        path.LineTo(new PointD(box.Right - inset, box.Bottom - inset));
        path.LineTo(new PointD(box.X + inset, box.Bottom - inset));
        path.Close();
        page.DrawPath(path.Build(), pen);
    }

    private static void Center(PictureBuilder page, TextLine line, double x, double y, Rgba32 ink)
    {
        var text = LayeredLayout.Measure(line);
        page.DrawText(line, new PointD(x - text.X - text.Width / 2, y - text.Y - text.Height / 2), ink);
    }

    private static TextLine Fit(string text, TextStyle style, double scale, double width, double height)
    {
        var box = LayeredLayout.Measure(TextLayout.SingleLine(text, style));
        scale = Math.Min(scale, Math.Min(width / box.Width, height / box.Height));
        if (scale < 0.4)
        {
            throw new InvalidOperationException("Leave more room for the diagram labels and caption on this page.");
        }

        return TextLayout.SingleLine(text, new TextStyle(style.Face, style.Size * scale)
        {
            FallbackFaces = style.FallbackFaces,
            UnsupportedText = style.UnsupportedText,
            Language = style.Language,
            Features = style.Features,
        });
    }
}
