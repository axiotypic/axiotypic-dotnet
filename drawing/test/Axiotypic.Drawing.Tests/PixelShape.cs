// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing.Tests;

/// <summary>The area that a fill or a stroke covers, in the coordinates of its path.</summary>
internal abstract class PixelShape
{
    // On a curve 100 units long, the straight lines stay within about 0.01 units of it.
    private const int LinesPerCurve = 32;

    /// <summary>Gets a rectangle around the area, or no value for an empty one.</summary>
    internal abstract RectD? Bounds { get; }

    internal static PixelShape OfFill(Path2D path)
    {
        return new FillShape(path);
    }

    internal static PixelShape OfStroke(Path2D path, Pen pen)
    {
        return new StrokeShape(path, pen);
    }

    internal abstract bool Covers(PointD point);

    /// <summary>Turns every contour into straight lines.</summary>
    private static List<Contour> Flatten(Path2D path)
    {
        var contours = new List<Contour>();
        var points = path.Points;
        foreach (var command in path.Commands)
        {
            switch (command)
            {
                case PathCommand.Move:
                    contours.Add(new(points[0]));
                    points = points[1..];
                    break;
                case PathCommand.Line:
                    contours[^1].Add(points[0], isCorner: true);
                    points = points[1..];
                    break;
                case PathCommand.Quadratic:
                    AddCurve(contours[^1], [contours[^1].End, points[0], points[1]]);
                    points = points[2..];
                    break;
                case PathCommand.Cubic:
                    AddCurve(contours[^1], [contours[^1].End, points[0], points[1], points[2]]);
                    points = points[3..];
                    break;
                case PathCommand.Close:
                    contours[^1].Close();
                    break;
                default:
                    throw new InvalidOperationException($"Unknown command {command}.");
            }
        }

        return contours;

        static void AddCurve(Contour contour, PointD[] controls)
        {
            for (var line = 1; line <= LinesPerCurve; line++)
            {
                // De Casteljau's method. Mix neighbors until one point is left.
                var t = (double)line / LinesPerCurve;
                var mixed = controls;
                while (mixed.Length > 1)
                {
                    mixed = [.. mixed.Zip(mixed.Skip(1), (from, to) => from + ((to - from) * t))];
                }

                contour.Add(mixed[0], isCorner: line == LinesPerCurve);
            }
        }
    }

    private static RectD? Around(IEnumerable<PointD> points)
    {
        var all = points.ToArray();
        return all.Length == 0
            ? null
            : RectD.FromCorners(
                new(all.Min(point => point.X), all.Min(point => point.Y)),
                new(all.Max(point => point.X), all.Max(point => point.Y)));
    }

    /// <summary>One contour as straight lines. No two neighboring points are the same.</summary>
    private sealed class Contour(PointD start)
    {
        internal List<PointD> Points { get; } = [start];

        /// <summary>Gets whether each point is a corner. The others are inside a curve.</summary>
        internal List<bool> Corners { get; } = [true];

        internal bool IsClosed { get; private set; }

        internal PointD End => Points[^1];

        internal void Add(PointD point, bool isCorner)
        {
            if (point == End)
            {
                Corners[^1] |= isCorner;
                return;
            }

            Points.Add(point);
            Corners.Add(isCorner);
        }

        internal void Close()
        {
            IsClosed = true;
            if (Points.Count > 1 && End == Points[0])
            {
                Points.RemoveAt(Points.Count - 1);
                Corners.RemoveAt(Corners.Count - 1);
            }
        }
    }

    private sealed class FillShape : PixelShape
    {
        private readonly List<Contour> _contours;
        private readonly FillRule _rule;

        internal FillShape(Path2D path)
        {
            _contours = Flatten(path);
            _rule = path.FillRule;
            Bounds = Around(_contours.SelectMany(contour => contour.Points));
        }

        internal override RectD? Bounds { get; }

        internal override bool Covers(PointD point)
        {
            // Count the edges that cross a line from the point to the right. The two rules differ only in the end.
            var (total, crossings) = (0, 0);
            foreach (var contour in _contours)
            {
                var from = contour.End;
                foreach (var to in contour.Points)
                {
                    if (from.Y <= point.Y != to.Y <= point.Y
                        && from.X + ((point.Y - from.Y) / (to.Y - from.Y) * (to.X - from.X)) > point.X)
                    {
                        total += to.Y > from.Y ? 1 : -1;
                        crossings++;
                    }

                    from = to;
                }
            }

            return _rule == FillRule.EvenOdd ? crossings % 2 == 1 : total != 0;
        }
    }

    /// <summary>A stroke as a set of convex polygons, which can overlap.</summary>
    private sealed class StrokeShape : PixelShape
    {
        private readonly List<PointD[]> _polygons = [];
        private readonly Pen _pen;
        private readonly double _half;

        internal StrokeShape(Path2D path, Pen pen)
        {
            _pen = pen;
            _half = pen.Width / 2;
            foreach (var contour in Flatten(path))
            {
                if (contour.Points.Count == 1)
                {
                    AddDot(contour.Points[0], new(1, 0));
                }
                else if (pen.Dashes.IsEmpty)
                {
                    AddLine(contour.Points, contour.Corners, contour.IsClosed);
                }
                else
                {
                    AddDashes(contour);
                }
            }

            Bounds = Around(_polygons.SelectMany(polygon => polygon));
        }

        internal override RectD? Bounds { get; }

        internal override bool Covers(PointD point)
        {
            return _polygons.Exists(polygon => IsInside(polygon, point));
        }

        /// <summary>Finds whether a point is on the same side of every edge of a convex polygon.</summary>
        private static bool IsInside(PointD[] polygon, PointD point)
        {
            var (left, right) = (false, false);
            for (var i = 0; i < polygon.Length; i++)
            {
                var side = Cross(polygon[(i + 1) % polygon.Length] - polygon[i], point - polygon[i]);
                left |= side < 0;
                right |= side > 0;
                if (left && right)
                {
                    return false;
                }
            }

            return true;
        }

        private static double Cross(VectorD a, VectorD b)
        {
            return (a.X * b.Y) - (a.Y * b.X);
        }

        private static VectorD Direction(PointD from, PointD to)
        {
            return (to - from) * (1 / (to - from).Length);
        }

        /// <summary>Gets the vector from the middle of the stroke to one of its edges.</summary>
        private VectorD Across(VectorD direction)
        {
            return new(-direction.Y * _half, direction.X * _half);
        }

        private void AddLine(List<PointD> points, List<bool> corners, bool isClosed)
        {
            var count = points.Count;
            for (var i = 0; i < (isClosed ? count : count - 1); i++)
            {
                var (start, end) = (points[i], points[(i + 1) % count]);
                var direction = Direction(start, end);
                AddBar(start, end, direction);
                if (isClosed || i > 0)
                {
                    AddJoin(start, Direction(points[(i + count - 1) % count], start), direction, corners[i]);
                }
            }

            if (!isClosed)
            {
                AddCap(points[0], -Direction(points[0], points[1]));
                AddCap(points[^1], Direction(points[^2], points[^1]));
            }
        }

        private void AddBar(PointD start, PointD end, VectorD direction)
        {
            var across = Across(direction);
            _polygons.Add([start + across, end + across, end - across, start - across]);
        }

        private void AddJoin(PointD corner, VectorD before, VectorD after, bool isCorner)
        {
            // The gap is on the side that the path turns away from.
            var side = Cross(before, after) > 0 ? -1 : 1;
            var (first, second) = (Across(before) * side, Across(after) * side);
            var cosine = (before.X * after.X) + (before.Y * after.Y);

            // Inside a curve there is no join. The edge of the stroke turns with the path, as it does in a round join.
            if (!isCorner || _pen.Join == LineJoin.Round)
            {
                AddFan(corner, first, Math.Acos(Math.Clamp(cosine, -1, 1)) * -side);
                return;
            }

            var miter = 1 / Math.Sqrt(Math.Max(0, (1 + cosine) / 2));
            _polygons.Add(_pen.Join == LineJoin.Miter && miter <= _pen.MiterLimit
                ? [corner, corner + first, corner + ((first + second) * (1 / (1 + cosine))), corner + second]
                : [corner, corner + first, corner + second]);
        }

        private void AddCap(PointD end, VectorD outward)
        {
            if (_pen.Cap == LineCap.Round)
            {
                AddFan(end, Across(outward), -Math.PI);
            }
            else if (_pen.Cap == LineCap.Square)
            {
                AddBar(end, end + (outward * _half), outward);
            }
        }

        /// <summary>Adds the part of a disc that an edge sweeps when it turns by an angle of up to half a turn.</summary>
        private void AddFan(PointD center, VectorD edge, double angle)
        {
            // The straight sides stay within 1/800 of the radius of the disc.
            var steps = 1 + (int)(Math.Abs(angle) * 10);
            _polygons.Add([center, .. Enumerable.Range(0, steps + 1).Select(step =>
            {
                var (sin, cos) = Math.SinCos(angle * step / steps);
                return center + new VectorD((edge.X * cos) - (edge.Y * sin), (edge.X * sin) + (edge.Y * cos));
            })]);
        }

        /// <summary>Adds the two caps of a line or dash with no length.</summary>
        private void AddDot(PointD point, VectorD direction)
        {
            AddCap(point, direction);
            AddCap(point, -direction);
        }

        private void AddDashes(Contour contour)
        {
            // An odd pattern repeats after two rounds, because dashes and gaps change places.
            var pattern = _pen.Dashes.Length % 2 == 0 ? _pen.Dashes : [.. _pen.Dashes, .. _pen.Dashes];
            var left = _pen.DashPhase % pattern.Sum();
            left += left < 0 ? pattern.Sum() : 0;
            var index = 0;
            while (left > 0 && left >= pattern[index])
            {
                left -= pattern[index];
                index = (index + 1) % pattern.Length;
            }

            left = pattern[index] - left;
            var startsWithDash = index % 2 == 0;
            var dashes = new List<(List<PointD> Points, List<bool> Corners, VectorD End)>();
            var dash = new List<PointD> { contour.Points[0] };
            var corners = new List<bool> { true };
            var count = contour.Points.Count;
            var direction = new VectorD(1, 0);
            for (var i = 0; i < (contour.IsClosed ? count : count - 1); i++)
            {
                var (at, end) = (contour.Points[i], contour.Points[(i + 1) % count]);
                direction = Direction(at, end);
                while ((end - at).Length is var rest && left <= rest)
                {
                    at += direction * left;
                    EndDash(at);
                    index = (index + 1) % pattern.Length;
                    left = pattern[index];
                    (dash, corners) = ([at], [true]);
                }

                left -= (end - at).Length;
                Extend(end, contour.Corners[(i + 1) % count]);
            }

            // A dash that starts exactly at the end of the contour is not part of it.
            var endsWithDash = dash.Count > 1 && index % 2 == 0;
            if (endsWithDash)
            {
                EndDash(dash[^1]);
            }

            if (contour.IsClosed && startsWithDash && endsWithDash)
            {
                // The last dash runs on into the first one, as it does in Chromium.
                var (points, flags, _) = dashes[^1];
                dashes.RemoveAt(dashes.Count - 1);
                if (dashes.Count == 0)
                {
                    AddLine(contour.Points, contour.Corners, isClosed: true);
                    return;
                }

                dashes[0] = ([.. points, .. dashes[0].Points.Skip(1)],
                    [.. flags.SkipLast(1), contour.Corners[0], .. dashes[0].Corners.Skip(1)],
                    dashes[0].End);
            }

            foreach (var (points, flags, end) in dashes)
            {
                if (points.Count == 1)
                {
                    AddDot(points[0], end);
                }
                else
                {
                    AddLine(points, flags, isClosed: false);
                }
            }

            void Extend(PointD point, bool isCorner)
            {
                if (point != dash[^1])
                {
                    dash.Add(point);
                    corners.Add(isCorner);
                }
            }

            void EndDash(PointD point)
            {
                // Every second length is a gap.
                if (index % 2 == 0)
                {
                    Extend(point, isCorner: true);
                    dashes.Add((dash, corners, direction));
                }
            }
        }
    }
}
