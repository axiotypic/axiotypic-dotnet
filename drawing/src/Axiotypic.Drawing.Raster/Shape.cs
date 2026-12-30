// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing.Raster;

/// <summary>Nonhorizontal edges, sorted once so copies of a symbol can share them.</summary>
internal sealed class Shape(Affine2D transform, FillRule rule, WorkLimit limit)
{
    // Less than a tenth of the distance between coverage samples.
    internal const double Tolerance = 0.01;

    internal FillRule Rule => rule;

    internal List<Edge> Edges { get; } = [];

    internal double Bottom { get; private set; } = double.NegativeInfinity;

    internal bool ConstantAcrossRow { get; private set; } = true;

    internal static Shape Create(Path2D path, Affine2D transform, Pen? pen, WorkLimit limit, Action<Shape>? sink = null, double from = double.NegativeInfinity, double to = double.PositiveInfinity)
    {
        var shape = new Shape(transform, pen is null ? path.FillRule : FillRule.NonZero, limit);
        shape._sink = sink; shape.From = from; shape.To = to;
        var stroke = pen is null ? null : new Stroke(shape, pen, transform, limit);
        var points = path.Points;
        var start = default(PointD);
        var last = start;
        var open = false;
        foreach (var command in path.Commands)
        {
            limit.Step();
            switch (command)
            {
                case PathCommand.Move:
                    if (open)
                    {
                        Finish(false);
                    }

                    start = last = points[0];
                    stroke?.Start(start);
                    points = points[1..];
                    open = true;
                    break;
                case PathCommand.Line:
                    Line(points[0], true);
                    points = points[1..];
                    break;
                case PathCommand.Quadratic:
                    // Elevating the degree keeps the same curve and its endpoint directions.
                    Curve(last, last + ((points[0] - last) * (2.0 / 3)),
                        points[1] + ((points[0] - points[1]) * (2.0 / 3)), points[1]);
                    points = points[2..];
                    break;
                case PathCommand.Cubic:
                    Curve(last, points[0], points[1], points[2]);
                    points = points[3..];
                    break;
                case PathCommand.Close:
                    Finish(true);
                    open = false;
                    break;
                default:
                    throw new InvalidOperationException("Unknown path command.");
            }
        }

        if (open)
        {
            Finish(false);
        }

        if (sink is not null) { shape._sink = null; if (shape.Edges.Count > 0) { shape.Edges.Sort(static (a, b) => a.Top.CompareTo(b.Top)); sink(shape); } return shape; }
        shape.Edges.Sort(static (a, b) => a.Top.CompareTo(b.Top));
        return shape;

        void Finish(bool closed)
        {
            if (stroke is null)
            {
                shape.Add(last, start);
            }
            else
            {
                stroke.Finish(closed);
            }
        }

        void Line(PointD end, bool corner)
        {
            if (stroke is null)
            {
                shape.Add(last, end);
            }
            else
            {
                stroke.Line(end, corner);
            }

            last = end;
        }

        void Curve(PointD a, PointD b, PointD c, PointD d)
        {
            var first = stroke?.Count ?? 0;
            Flatten(a, b, c, d, 0, true);
            stroke?.Tangents(first, a, b, c, d);
        }

        void Flatten(PointD a, PointD b, PointD c, PointD d, int depth, bool corner)
        {
            // Linear interpolation errs by at most max |f''| / 8. A cubic's second derivative
            // interpolates between six times the two second differences of its control points.
            var ab = b - a;
            var bc = c - b;
            var cd = d - c;
            if (Math.Max(transform.Transform(bc - ab).Length, transform.Transform(cd - bc).Length) * 0.75 <= Tolerance)
            {
                Line(d, corner);
                return;
            }

            if (depth == 16)
            {
                throw new InvalidOperationException("A curve needs more than 16 levels of subdivision.");
            }

            var p = a + (ab * 0.5);
            var q = b + (bc * 0.5);
            var r = c + (cd * 0.5);
            var s = p + ((q - p) * 0.5);
            var t = q + ((r - q) * 0.5);
            var middle = s + ((t - s) * 0.5);
            Flatten(a, p, s, middle, depth + 1, false);
            Flatten(middle, t, r, d, depth + 1, corner);
        }
    }

    private Action<Shape>? _sink; internal double From = double.NegativeInfinity, To = double.PositiveInfinity;
    // Only between whole polygons, each of which is closed.
    internal void Flush() { if (_sink is { } sink && Edges.Count >= Flags.Part) { Edges.Sort(static (a, b) => a.Top.CompareTo(b.Top)); sink(this); Edges.Clear(); Bottom = double.NegativeInfinity; } }

    // Every part of a stroke winds the same way. Nonzero winding then paints an overlap only once.
    internal void Polygon(ReadOnlySpan<PointD> points)
    {
        var last = points[^1];
        foreach (var point in points)
        {
            Add(last, point);
            last = point;
        }
    }

    internal void Add(PointD a, PointD b)
    {
        limit.Step();
        var from = transform.Transform(a);
        var to = transform.Transform(b);
        if (_sink is not null && Flags.Cull && (Math.Max(from.Y, to.Y) <= From || Math.Min(from.Y, to.Y) >= To)) return;
        if (from.Y != to.Y)
        {
            if (_sink is null) limit.Edge();
            var down = from.Y < to.Y;
            var (p, q) = down ? (from, to) : (to, from);
            ConstantAcrossRow &= p.X == q.X && double.IsInteger(p.Y) && double.IsInteger(q.Y);
            Edges.Add(new(p.X, p.Y, q.X, q.Y, down ? 1 : -1));
            Bottom = Math.Max(Bottom, q.Y);
        }
    }

    internal readonly record struct Edge(double X, double Top, double EndX, double Bottom, int Direction)
    {
        internal double At(double y)
        {
            if (X == EndX || y == Top)
            {
                return X;
            }

            // Once the spacing of X coordinates reaches 1/4096 pixel, subtracting
            // a large displacement can lose the entire visible part of an edge.
            if (Math.Max(Math.Abs(X), Math.Abs(EndX)) >= 1L << 40)
            {
                return DistantIntersection(y);
            }

            // Interpolate the displacement. Weighting both endpoints can round a diagonal
            // away from an exact sample center and change which side owns that sample.
            var height = Bottom - Top;
            var t = double.IsFinite(height)
                ? (y - Top) / height
                : ((y / 2) - (Top / 2)) / ((Bottom / 2) - (Top / 2));
            return X + (t * (EndX - X));
        }

        private double DistantIntersection(double y)
        {
            // Evaluate the line equation with the sample ordinate separate from the endpoints.
            // Scale all ordinates by the same power of two so the products cannot overflow.
            var shift = -Math.ILogB(Math.Max(Math.Abs(Top), Math.Abs(Bottom))) - 2;
            var top = Math.ScaleB(Top, shift);
            var bottom = Math.ScaleB(Bottom, shift);

            // Recover the rounding error of the subtracted product when the two almost cancel.
            var product = EndX * top;
            var error = Math.FusedMultiplyAdd(-EndX, top, product);
            var intercept = Math.FusedMultiplyAdd(X, bottom, -product) + error;
            var halfWidth = (EndX / 2) - (X / 2);
            var height = bottom - top;
            var slope = halfWidth / height;
            var ordinate = Math.ScaleB(y, shift + 1);
            return double.IsFinite(slope)
                ? Math.FusedMultiplyAdd(slope, ordinate, intercept / height)
                : Math.FusedMultiplyAdd(halfWidth, ordinate, intercept) / height;
        }
    }
}
