// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography;

namespace Axiotypic.Drawing
{
    public sealed class SvgOptions
    {
        public string? Title { get; init; }

        public string? Description { get; init; }
    }

    public static class SvgWriter
    {
        public static void Write(Picture picture, Stream stream) => throw null!;

        public static void Write(Picture picture, Stream stream, SvgOptions options) => throw null!;
    }
}

namespace Axiotypic.Drawing.Text
{
    /// <summary>
    /// The text bridge. These two methods have bodies, to show that the public Typography API is enough to draw a line.
    /// B2 replaces them. It also records the original text, which needs access to the inside of Drawing.
    /// </summary>
    public static class TextDrawing
    {
        public static RectD ToRectD(this TextBounds bounds, PointD baseline) =>
            RectD.FromCorners(
                new PointD(baseline.X + bounds.Left, baseline.Y + bounds.Top),
                new PointD(baseline.X + bounds.Right, baseline.Y + bounds.Bottom));

        public static void DrawText(this PictureBuilder picture, TextLine line, PointD baseline, Rgba32 color)
        {
            ArgumentNullException.ThrowIfNull(picture);
            ArgumentNullException.ThrowIfNull(line);

            foreach (var run in line.Runs)
            {
                foreach (var glyph in run.Glyphs.GroupBy(glyph => glyph.GlyphId))
                {
                    var outline = run.Face.GetOutline(glyph.Key);
                    if (outline.Segments.IsEmpty)
                    {
                        continue;
                    }

                    PointD[] origins =
                    [
                        .. glyph.Select(g => new PointD(
                            baseline.X + g.OriginX + g.OffsetX,
                            baseline.Y + g.OriginY + g.OffsetY)),
                    ];
                    picture.DrawSymbols(ToPath(outline, run.Size / run.Face.UnitsPerEm), origins, color);
                }
            }
        }

        private static Path2D ToPath(GlyphOutline outline, double scale)
        {
            // Font units point up and the page points down.
            PointD Map(double x, double y) => new(scale * x, -scale * y);

            var path = new PathBuilder();
            foreach (var segment in outline.Segments)
            {
                var end = Map(segment.X, segment.Y);
                var control1 = Map(segment.Control1X, segment.Control1Y);
                var control2 = Map(segment.Control2X, segment.Control2Y);
                switch (segment.Kind)
                {
                    case OutlineSegmentKind.Move:
                        path.MoveTo(end);
                        break;
                    case OutlineSegmentKind.Line:
                        path.LineTo(end);
                        break;
                    case OutlineSegmentKind.Quadratic:
                        path.QuadraticTo(control1, end);
                        break;
                    case OutlineSegmentKind.Cubic:
                        path.CubicTo(control1, control2, end);
                        break;
                    case OutlineSegmentKind.Close:
                        path.Close();
                        break;
                    default:
                        throw new InvalidOperationException($"Unknown segment {segment.Kind}.");
                }
            }

            return path.Build();
        }
    }
}
