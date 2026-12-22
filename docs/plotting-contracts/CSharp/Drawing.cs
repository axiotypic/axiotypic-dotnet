// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography;

namespace Axiotypic.Drawing
{
    public readonly record struct PointD(double X, double Y)
    {
        public static VectorD operator -(PointD end, PointD start) => throw null!;

        public static PointD operator +(PointD point, VectorD displacement) => throw null!;

        // CA2225 asks for a named method beside each operator.
        public VectorD Subtract(PointD start) => throw null!;

        public PointD Add(VectorD displacement) => throw null!;
    }

    /// <summary>A displacement. A translation leaves it unchanged.</summary>
    public readonly record struct VectorD(double X, double Y);

    public readonly record struct SizeD(double Width, double Height);

    public readonly record struct RectD(double X, double Y, double Width, double Height)
    {
        /// <summary>Takes two opposite corners in any order.</summary>
        public static RectD FromCorners(PointD first, PointD second) => throw null!;
    }

    /// <summary>A transform. The default value has no inverse, so start from <see cref="Identity"/>.</summary>
    public readonly record struct Affine2D
    {
        public static Affine2D Identity => throw null!;

        public static Affine2D Translation(double x, double y) => throw null!;

        public static Affine2D Scaling(double x, double y) => throw null!;

        /// <summary>A positive angle turns x toward y, which is clockwise on the page.</summary>
        public static Affine2D RotationDegrees(double degrees) => throw null!;

        /// <summary>Applies this transform first and <paramref name="next"/> second.</summary>
        public Affine2D Then(Affine2D next) => throw null!;

        public PointD Transform(PointD point) => throw null!;

        public VectorD Transform(VectorD vector) => throw null!;

        public bool TryInvert(out Affine2D inverse) => throw null!;
    }

    /// <summary>An sRGB color with straight alpha.</summary>
    public readonly record struct Rgba32(byte R, byte G, byte B, byte A);

    /// <summary>Named colors with their CSS values. This lists only the ones that the examples use.</summary>
    public static class Colors
    {
        public static Rgba32 Black => throw null!;

        public static Rgba32 Gray => throw null!;

        public static Rgba32 SteelBlue => throw null!;

        public static Rgba32 White => throw null!;
    }

    public sealed class Pen
    {
        public Pen(Rgba32 color, double width) => throw null!;
    }

    public enum FillRule
    {
        NonZero,
        EvenOdd,
    }

    /// <summary>Records a path. Each contour starts with <see cref="MoveTo"/>, even after <see cref="Close"/>.</summary>
    public sealed class PathBuilder
    {
        public PathBuilder(FillRule fillRule = FillRule.NonZero) => throw null!;

        public void MoveTo(PointD start) => throw null!;

        public void LineTo(PointD end) => throw null!;

        public void QuadraticTo(PointD control, PointD end) => throw null!;

        public void CubicTo(PointD control1, PointD control2, PointD end) => throw null!;

        public void Close() => throw null!;

        /// <summary>Adds a closed ellipse made of eight cubic curves.</summary>
        public void AddEllipse(PointD center, double radiusX, double radiusY) => throw null!;

        public Path2D Build() => throw null!;
    }

    public sealed class Path2D
    {
        private Path2D() { }

        /// <summary>The geometric bounds, or no value for an empty path.</summary>
        public RectD? Bounds => throw null!;
    }

    public sealed class PictureBuilder
    {
        public PictureBuilder(SizeD size) => throw null!;

        public void FillRectangle(RectD rectangle, Rgba32 color) => throw null!;

        /// <summary>Fills all the rectangles as one path, so no line shows where two of them meet.</summary>
        public void FillRectangles(ReadOnlySpan<RectD> rectangles, Rgba32 color) => throw null!;

        public void FillPath(Path2D path, Rgba32 color) => throw null!;

        public void DrawPath(Path2D path, Pen pen) => throw null!;

        public void DrawLine(PointD start, PointD end, Pen pen) => throw null!;

        public void DrawPolyline(ReadOnlySpan<PointD> points, Pen pen) => throw null!;

        /// <summary>Draws one shape at every position, with the same fill.</summary>
        public void DrawSymbols(Path2D symbol, ReadOnlySpan<PointD> positions, Rgba32 fill) => throw null!;

        public void DrawSymbols(Path2D symbol, ReadOnlySpan<PointD> positions, Rgba32 fill, Pen outline) => throw null!;

        /// <exception cref="ArgumentException"><paramref name="transform"/> has no inverse.</exception>
        public void DrawPicture(Picture picture, Affine2D transform) => throw null!;

        /// <param name="picture">The picture to nest.</param>
        /// <param name="transform">The transform from <paramref name="picture"/> to this one.</param>
        /// <param name="clip">A rectangle in the coordinates of <paramref name="picture"/>.</param>
        /// <exception cref="ArgumentException"><paramref name="transform"/> has no inverse.</exception>
        public void DrawPicture(Picture picture, Affine2D transform, RectD clip) => throw null!;

        public Picture Build() => throw null!;
    }

    public sealed class Picture
    {
        private Picture() { }

        public SizeD Size => throw null!;

        /// <summary>A rectangle that holds everything painted, or no value when nothing is.</summary>
        public RectD? InkBounds => throw null!;
    }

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
