// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography.Internal.Layout;

/// <summary>The edges of painted shapes, with y pointing up. They are in font units until <see cref="Place"/>.</summary>
internal readonly record struct Ink(double Left, double Bottom, double Right, double Top)
{
    /// <summary>Gets the edges of a glyph, or no value if it paints nothing.</summary>
    public static Ink? Of(GlyphOutline outline)
    {
        Ink? ink = null;
        var contour = default(Ink);
        var area = default(Area);
        double x = 0;
        double y = 0;
        foreach (var segment in outline.Segments)
        {
            switch (segment.Kind)
            {
                case OutlineSegmentKind.Move:
                    contour = new(segment.X, segment.Y, segment.X, segment.Y);
                    area = new(segment.X, segment.Y);
                    break;
                case OutlineSegmentKind.Line:
                    contour = contour.With(segment.X, segment.Y);
                    area.Add(segment.X, segment.Y);
                    break;
                case OutlineSegmentKind.Quadratic:
                    // The control point is not painted, so find where the curve turns back.
                    contour = contour.With(segment.X, segment.Y)
                        .With(Turn(x, segment.Control1X, segment.X), Turn(y, segment.Control1Y, segment.Y));
                    area.Add(segment.Control1X, segment.Control1Y);
                    area.Add(segment.X, segment.Y);
                    break;
                case OutlineSegmentKind.Close:
                    if (area.IsFilled)
                    {
                        ink = contour.Union(ink);
                    }

                    break;
                default:
                    throw new InvalidOperationException($"A TrueType outline has no {segment.Kind}.");
            }

            (x, y) = (segment.X, segment.Y);
        }

        return ink;
    }

    /// <summary>Gets the edges around this ink and another.</summary>
    public Ink Union(Ink? other)
    {
        return other is { } ink ? With(ink.Left, ink.Bottom).With(ink.Right, ink.Top) : this;
    }

    /// <summary>Gets the edges on the page, still with y pointing up.</summary>
    /// <param name="scale">The length of a font unit on the page.</param>
    /// <param name="x">How far to move the glyph to the right first, in font units.</param>
    /// <param name="y">How far to move it up, in font units.</param>
    /// <param name="offset">How far to move it to the right afterwards, on the page.</param>
    public Ink Place(double scale, double x, double y, double offset)
    {
        return new(offset + (scale * (Left + x)), scale * (Bottom + y), offset + (scale * (Right + x)), scale * (Top + y));
    }

    private Ink With(double x, double y)
    {
        return new(Math.Min(Left, x), Math.Min(Bottom, y), Math.Max(Right, x), Math.Max(Top, y));
    }

    // The furthest coordinate of a quadratic curve between its ends, or its end if the ends are the furthest. The
    // derivative is zero where t = (start - control) / (start - 2 * control + end).
    private static double Turn(double start, double control, double end)
    {
        if (control >= Math.Min(start, end) && control <= Math.Max(start, end))
        {
            return end;
        }

        var t = (start - control) / (start - (2 * control) + end);
        return ((1 - t) * (1 - t) * start) + (2 * t * (1 - t) * control) + (t * t * end);
    }

    // Finds out whether a contour leaves a straight line. If it does not, there is nothing to fill. Some fonts mark a
    // position with a contour of one point.
    private struct Area(double startX, double startY)
    {
        private double _x;
        private double _y;
        private double _largest;

        public bool IsFilled { get; private set; }

        public void Add(double x, double y)
        {
            // The cross product below is zero for a point on the line. The points of a scaled component are rounded, by an
            // amount that depends on their distance from the origin, so allow for that. A real difference is far larger,
            // because fonts store whole numbers up to 32,767.
            _largest = Math.Max(_largest, Math.Max(Math.Abs(x), Math.Abs(y)));
            x -= startX;
            y -= startY;
            if (_x == 0 && _y == 0)
            {
                (_x, _y) = (x, y);
                return;
            }

            var length = Math.Abs(_x) + Math.Abs(_y) + Math.Abs(x) + Math.Abs(y);
            IsFilled |= Math.Abs((_x * y) - (_y * x)) > 1e-13 * _largest * length;
        }
    }
}
