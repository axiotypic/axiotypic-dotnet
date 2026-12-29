// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Text;
using Axiotypic.Typography;

namespace Axiotypic.Causal.Plot;

internal static class DiagramDrawing
{
    // The normal size of a caption, and the least size of a caption or a role, as a share of the size of a label.
    internal const double CaptionScale = 0.85;
    private const double LeastScale = 0.4;

    internal static Picture Draw(SizeD size, ImmutableArray<DiagramNode> nodes, Dictionary<DagVariable, DiagramLabel> labels,
        ImmutableArray<DiagramArrow> arrows, DiagramDirection direction, TextStyle style, TextLine? caption)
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
            var head = new PathBuilder();
            head.MoveTo(tip);
            head.LineTo(FromTip(-halfWidth, 0.55 * em));
            head.LineTo(FromTip(halfWidth, 0.55 * em));
            head.Close();

            // Stop the shaft inside the triangle so a thick stroke cannot blunt the tip.
            var shaft = arrow.Points.ToArray();
            shaft[^1] = FromTip(0, 0.3 * em);
            page.DrawPolyline(shaft, pen);
            page.FillPath(head.Build(), pen.Color);

            // Gives a point beside the arrow, at a distance back from its tip.
            PointD FromTip(double side, double back)
            {
                var offset = direction.Turn(new PointD(side, -back));
                return new(tip.X + offset.X, tip.Y + offset.Y);
            }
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

            var label = labels[node.Variable];
            double height = label.Lines.Length * label.LineHeight;
            double top = node.Center.Y - height / 2;
            if (node.IsTreatment || node.IsOutcome)
            {
                // Use the existing vertical padding. Changing a node's size would move the rest of the graph.
                var role = Fit(node.IsTreatment ? "Treatment" : "Outcome", style, 0.64, box.Width - 0.4 * em, 0.7 * em)
                    ?? throw new InvalidOperationException("The outline has too little room for the treatment or outcome label in this font.");
                double space = DiagramLabel.Measure(role).Height + 0.04 * em;
                Center(page, role, node.Center.X, node.Center.Y - (height + 0.04 * em) / 2, accent.Color);
                top += space / 2;
            }

            foreach (var line in label.Lines)
            {
                Center(page, line, node.Center.X, top + label.LineHeight / 2, ink);
                top += label.LineHeight;
            }
        }

        if (caption is not null)
        {
            double space = CaptionSpace(size, nodes, out bool below);
            Center(page, caption, size.Width / 2, below ? size.Height - space / 2 : space / 2, ink);
        }

        return page.Build();
    }

    /// <summary>Gives the height of the larger space above or below the nodes.</summary>
    internal static double CaptionSpace(SizeD size, ImmutableArray<DiagramNode> nodes, out bool below)
    {
        double top = nodes.Min(node => node.Bounds.Y);
        double bottom = size.Height - nodes.Max(node => node.Bounds.Bottom);
        below = bottom >= top;
        return Math.Max(top, bottom);
    }

    /// <summary>Gives the page width and the space above or below the nodes that a caption needs at its normal size.</summary>
    internal static SizeD MeasureCaption(string caption, TextStyle style)
    {
        var box = DiagramLabel.Measure(TextLayout.SingleLine(caption, style));
        return new(CaptionScale * box.Width + style.Size, CaptionScale * box.Height + 0.3 * style.Size);
    }

    /// <summary>Sets a caption in the space beside the nodes, or gives null if it would be too small to read.</summary>
    internal static TextLine? SetCaption(string caption, TextStyle style, SizeD size, ImmutableArray<DiagramNode> nodes) =>
        Fit(caption, style, CaptionScale, size.Width - style.Size, CaptionSpace(size, nodes, out _) - 0.3 * style.Size);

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
        var text = DiagramLabel.Measure(line);
        page.DrawText(line, new PointD(x - text.X - text.Width / 2, y - text.Y - text.Height / 2), ink);
    }

    private static TextLine? Fit(string text, TextStyle style, double scale, double width, double height)
    {
        var box = DiagramLabel.Measure(TextLayout.SingleLine(text, style));
        scale = Math.Min(scale, Math.Min(width / box.Width, height / box.Height));
        return scale < LeastScale ? null : TextLayout.SingleLine(text, new TextStyle(style.Face, style.Size * scale)
        {
            FallbackFaces = style.FallbackFaces,
            UnsupportedText = style.UnsupportedText,
            Language = style.Language,
            Features = style.Features,
        });
    }
}
