// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing.Raster;

/// <summary>Nonhorizontal edges, sorted once so copies of a symbol can share them.</summary>
internal sealed class Shape(Affine2D transform, FillRule rule, WorkLimit limit) : IOutline
{
    // Less than a tenth of the distance between coverage samples.
    internal const double Tolerance = 0.01;

    private const int MaximumSubdivision = 16;

    internal FillRule Rule => rule;

    internal List<Edge> Edges { get; } = [];

    /// <summary>Gets the parts of a long stroke, which replace the edges, or null for any other shape.</summary>
    internal StrokeParts? Parts { get; private init; }

    internal double Bottom { get; private set; } = double.NegativeInfinity;

    internal bool ConstantAcrossRow { get; private set; } = true;

    /// <summary>Finds the edges of a fill or a stroke, or the parts of a stroke whose path has at least the minimum points.</summary>
    /// <remarks>
    /// A stroke leaves out edges that no sample can see. Set <paramref name="whole"/> to keep them. The result is the same
    /// either way.
    /// </remarks>
    internal static Shape Create(
        Path2D path, Affine2D transform, Pen? pen, WorkLimit limit, int minimumPoints = int.MaxValue, bool whole = false)
    {
        var shape = new Shape(transform, pen is null ? path.FillRule : FillRule.NonZero, limit)
        {
            Parts = pen is null ? null : StrokeParts.TryCreate(path, transform, pen, minimumPoints, limit),
        };
        var stroke = pen is null ? null : new Stroke(shape, pen, transform, limit, whole);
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

            if (depth == MaximumSubdivision)
            {
                throw new RasterizationException(
                    RasterizationFailureReason.CurveTooLarge, MaximumSubdivision, "A curve needs more than 16 levels of subdivision.");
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

    public void Add(PointD a, PointD b)
    {
        limit.Step();
        if (Edge.TryCreate(transform.Transform(a), transform.Transform(b)) is { } edge)
        {
            limit.Edge();
            ConstantAcrossRow &= edge.X == edge.EndX && double.IsInteger(edge.Top) && double.IsInteger(edge.Bottom);
            Edges.Add(edge);
            Bottom = Math.Max(Bottom, edge.Bottom);
        }
    }

    internal readonly record struct Edge(double X, double Top, double EndX, double Bottom, int Direction)
    {
        // At this magnitude the spacing reaches 1/4096 pixel. Subtracting a large displacement
        // can lose the entire visible part of an edge.
        internal static bool IsDistant(double coordinate)
        {
            return Math.Abs(coordinate) >= 1L << 40;
        }

        /// <summary>Makes an edge between two points, or nothing if they are level.</summary>
        internal static Edge? TryCreate(PointD from, PointD to)
        {
            return from.Y == to.Y ? null
                : from.Y < to.Y ? new(from.X, from.Y, to.X, to.Y, 1)
                : new(to.X, to.Y, from.X, from.Y, -1);
        }

        internal Edge Translate(PointD offset)
        {
            return new(Finite.Result(X + offset.X), Finite.Result(Top + offset.Y),
                Finite.Result(EndX + offset.X), Finite.Result(Bottom + offset.Y), Direction);
        }

        internal double At(double y)
        {
            if (X == EndX || y == Top)
            {
                return X;
            }

            if (IsDistant(X) || IsDistant(EndX))
            {
                return DistantIntersection(y);
            }

            // Multiply first to preserve sample centers on integer diagonals. If the product rounds,
            // interpolate by the fraction so an exact midpoint stays on the edge.
            var height = Bottom - Top;
            var width = EndX - X;
            if (double.IsFinite(height))
            {
                var down = y - Top;
                var product = down * width;
                var exact = double.IsNormal(product) && Outward.ProductError(down, width, product) == 0;
                return X + (exact ? product / height : down / height * width);
            }

            var t = ((y / 2) - (Top / 2)) / ((Bottom / 2) - (Top / 2));
            return X + (t * width);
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
