// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing.Tests;

/// <summary>The area that a fill or a stroke covers, in the coordinates of its path.</summary>
internal abstract class PixelShape
{
    // The straight lines stay this close to their curve, in pixels. The points that the renderer tests are 1/8 apart.
    private const double Tolerance = 0.01;

    // Enough for a curve about four million pixels across.
    private const double MostLinesPerCurve = 10_000;

    /// <summary>Gets a rectangle around the area, or no value for an empty one.</summary>
    internal abstract RectD? Bounds { get; }

    /// <param name="path">The path.</param>
    /// <param name="place">The transform from the path to pixels, which decides how closely to follow a curve.</param>
    internal static PixelShape OfFill(Path2D path, Affine2D place)
    {
        return new FillShape(path, place);
    }

    /// <param name="path">The path.</param>
    /// <param name="pen">The pen.</param>
    /// <param name="place">The transform from the path to pixels, which decides how closely to follow a curve.</param>
    internal static PixelShape OfStroke(Path2D path, Pen pen, Affine2D place)
    {
        return new StrokeShape(path, pen, place);
    }

    internal abstract bool Covers(PointD point);

    /// <summary>Turns every contour into straight lines.</summary>
    /// <param name="path">The path.</param>
    /// <param name="place">The transform from the path to pixels.</param>
    /// <param name="sliver">The distance up to which two neighboring points count as one.</param>
    private static List<Contour> Flatten(Path2D path, Affine2D place, double sliver)
    {
        var contours = new List<Contour>();
        var points = path.Points;
        foreach (var command in path.Commands)
        {
            switch (command)
            {
                case PathCommand.Move:
                    contours.Add(new(points[0], sliver));
                    points = points[1..];
                    break;
                case PathCommand.Line:
                    contours[^1].Add(points[0], isCorner: true);
                    points = points[1..];
                    break;
                case PathCommand.Quadratic:
                    contours[^1].AddCurve([contours[^1].End, points[0], points[1]], place);
                    points = points[2..];
                    break;
                case PathCommand.Cubic:
                    contours[^1].AddCurve([contours[^1].End, points[0], points[1], points[2]], place);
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
    }

    /// <summary>Counts the edges of a polygon that cross a line from a point to the right.</summary>
    /// <returns>The number that cross it, and the number that go down minus the number that go up.</returns>
    private static (int Crossings, int Turns) CountCrossings(PointD[] polygon, PointD point)
    {
        var (crossings, turns) = (0, 0);
        var from = polygon[^1];
        foreach (var to in polygon)
        {
            // Read every edge from its smaller Y, so that two polygons with a common edge leave no gap there.
            var (upper, lower) = from.Y < to.Y ? (from, to) : (to, from);
            if (upper.Y <= point.Y && point.Y < lower.Y
                && upper.X + ((point.Y - upper.Y) / (lower.Y - upper.Y) * (lower.X - upper.X)) > point.X)
            {
                crossings++;
                turns += from.Y < to.Y ? 1 : -1;
            }

            from = to;
        }

        return (crossings, turns);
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

    /// <summary>A point between two lines of a contour.</summary>
    /// <param name="Point">The position.</param>
    /// <param name="IsCorner">Whether the path has a point here. The others are inside a curve.</param>
    /// <param name="Before">The direction in which a curve arrives, or no value after a straight line.</param>
    /// <param name="After">The direction in which a curve leaves, or no value before a straight line.</param>
    private sealed record Node(PointD Point, bool IsCorner, VectorD? Before = null, VectorD? After = null);

    /// <summary>One contour as straight lines. No two neighboring points are within a sliver of each other.</summary>
    private sealed class Contour(PointD start, double sliver)
    {
        internal List<Node> Nodes { get; } = [new(start, IsCorner: true)];

        internal bool IsClosed { get; private set; }

        internal PointD End => Nodes[^1].Point;

        internal void Add(PointD point, bool isCorner)
        {
            if ((point - End).Length <= sliver)
            {
                Nodes[^1] = Nodes[^1] with { IsCorner = Nodes[^1].IsCorner || isCorner };
                return;
            }

            Nodes.Add(new(point, isCorner));
        }

        internal void AddCurve(PointD[] controls, Affine2D place)
        {
            // With one line, a curve of degree n strays from it by at most n(n - 1)/8 of its largest second difference.
            // Twice as many lines stray by a quarter of that.
            var degree = controls.Length - 1;
            var bend = Enumerable.Range(1, degree - 1).Max(i =>
                place.Transform((controls[i + 1] - controls[i]) - (controls[i] - controls[i - 1])).Length);
            var lines = Math.Max(1, Math.Ceiling(Math.Sqrt(degree * (degree - 1) / 8.0 * bend / Tolerance)));
            if (!(lines <= MostLinesPerCurve))
            {
                throw new InvalidOperationException($"A curve needs more than {MostLinesPerCurve} lines.");
            }

            var first = Nodes.Count;
            for (var line = 1; line <= lines; line++)
            {
                // De Casteljau's method. Mix neighbors until one point is left.
                var t = line / lines;
                var mixed = controls;
                while (mixed.Length > 1)
                {
                    mixed = [.. mixed.Zip(mixed.Skip(1), (from, to) => from + ((to - from) * t))];
                }

                Add(mixed[0], isCorner: line == lines);
            }

            if (Nodes.Count > first)
            {
                // The lines only come close to the direction of the curve at its ends. A join or a cap needs the exact one.
                Nodes[first - 1] = Nodes[first - 1] with { After = Leaving(controls) };
                Nodes[^1] = Nodes[^1] with { Before = -Leaving([.. controls.Reverse()]) };
            }
        }

        internal void Close()
        {
            IsClosed = true;
            while (Nodes.Count > 1 && (End - Nodes[0].Point).Length <= sliver)
            {
                Nodes[0] = Nodes[0] with { Before = Nodes[0].Before ?? Nodes[^1].Before };
                Nodes.RemoveAt(Nodes.Count - 1);
            }
        }

        /// <summary>Gets the direction from the first control point to the next one in another place.</summary>
        private VectorD Leaving(PointD[] controls)
        {
            return Direction(controls[0], controls.Skip(1).First(point => (point - controls[0]).Length > sliver));
        }
    }

    private static VectorD Direction(PointD from, PointD to)
    {
        return (to - from) * (1 / (to - from).Length);
    }

    private sealed class FillShape : PixelShape
    {
        private readonly PointD[][] _contours;
        private readonly FillRule _rule;

        internal FillShape(Path2D path, Affine2D place)
        {
            _contours = [.. Flatten(path, place, sliver: 0).Select(contour => contour.Nodes.Select(node => node.Point).ToArray())];
            _rule = path.FillRule;
            Bounds = Around(_contours.SelectMany(points => points));
        }

        internal override RectD? Bounds { get; }

        internal override bool Covers(PointD point)
        {
            var (crossings, turns) = (0, 0);
            foreach (var contour in _contours)
            {
                var one = CountCrossings(contour, point);
                crossings += one.Crossings;
                turns += one.Turns;
            }

            return _rule == FillRule.EvenOdd ? crossings % 2 == 1 : turns != 0;
        }
    }

    /// <summary>A stroke as a set of convex polygons, which can overlap.</summary>
    private sealed class StrokeShape : PixelShape
    {
        // A pattern that repeats more often than this in one contour takes too long to draw, or never ends.
        private const int MostRepeats = 10_000;

        private readonly List<(PointD[] Corners, RectD Bounds)> _polygons = [];
        private readonly Pen _pen;
        private readonly double _half;

        // Lengths up to this are rounding errors. It is far too small to see.
        private readonly double _sliver;

        // The largest angle between two sides of a round join or cap.
        private readonly double _fanStep;

        internal StrokeShape(Path2D path, Pen pen, Affine2D place)
        {
            _pen = pen;
            _half = pen.Width / 2;
            _sliver = pen.Width * 1e-6;

            // A side that spans an angle a of a circle of radius r strays from it by about ra²/8.
            var (across, down) = (place.Transform(new VectorD(_half, 0)).Length, place.Transform(new VectorD(0, _half)).Length);
            _fanStep = Math.Min(0.1, Math.Sqrt(8 * Tolerance / Math.Max(across + down, double.Epsilon)));
            foreach (var contour in Flatten(path, place, _sliver))
            {
                if (!pen.Dashes.IsEmpty)
                {
                    AddDashes(contour);
                }
                else if (contour.Nodes.Count == 1)
                {
                    AddDot(contour.Nodes[0].Point, new(1, 0));
                }
                else
                {
                    AddLine(contour.Nodes, contour.IsClosed);
                }
            }

            Bounds = Around(_polygons.SelectMany(polygon => polygon.Corners));
        }

        internal override RectD? Bounds { get; }

        internal override bool Covers(PointD point)
        {
            // A polygon with no area covers nothing, such as the join of two lines that go straight on.
            // Most polygons are nowhere near the point, so look at their bounds first.
            foreach (var (corners, bounds) in _polygons)
            {
                if (point.X >= bounds.X && point.X <= bounds.Right && point.Y >= bounds.Y && point.Y <= bounds.Bottom
                    && CountCrossings(corners, point).Turns != 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static double Cross(VectorD a, VectorD b)
        {
            return (a.X * b.Y) - (a.Y * b.X);
        }

        private void AddPolygon(PointD[] corners)
        {
            _polygons.Add((corners, Around(corners)!.Value));
        }

        /// <summary>Gets the vector from the middle of the stroke to one of its edges.</summary>
        private VectorD Across(VectorD direction)
        {
            return new(-direction.Y * _half, direction.X * _half);
        }

        private void AddLine(List<Node> nodes, bool isClosed)
        {
            var count = nodes.Count;
            var directions = Enumerable.Range(0, isClosed ? count : count - 1)
                .Select(i => Direction(nodes[i].Point, nodes[(i + 1) % count].Point)).ToArray();
            for (var i = 0; i < count; i++)
            {
                var node = nodes[i];
                VectorD? before = i > 0 ? directions[i - 1] : isClosed ? directions[^1] : null;
                VectorD? after = i < directions.Length ? directions[i] : null;
                var (arriving, leaving) = (node.Before ?? before, node.After ?? after);
                if (after is { } next)
                {
                    AddBar(node.Point, nodes[(i + 1) % count].Point, next);
                    AddTurn(node.Point, leaving!.Value, next);
                }

                if (before is { } last)
                {
                    AddTurn(node.Point, last, arriving!.Value);
                }

                if (before is null)
                {
                    AddCap(node.Point, -leaving!.Value);
                }
                else if (after is null)
                {
                    AddCap(node.Point, arriving!.Value);
                }
                else if (node.IsCorner)
                {
                    AddJoin(node.Point, arriving!.Value, leaving!.Value);
                }
                else
                {
                    AddTurn(node.Point, arriving!.Value, leaving!.Value);
                }
            }
        }

        private void AddBar(PointD start, PointD end, VectorD direction)
        {
            var across = Across(direction);

            // The joins and caps have corners at the start and end, so the bar has them too. See CountCrossings.
            AddPolygon([start + across, end + across, end, end - across, start - across, start]);
        }

        private void AddJoin(PointD corner, VectorD before, VectorD after)
        {
            if (_pen.Join == LineJoin.Round)
            {
                AddTurn(corner, before, after);
                return;
            }

            // The gap is on the side that the path turns away from.
            var side = Cross(before, after) > 0 ? -1 : 1;
            var (first, second) = (Across(before) * side, Across(after) * side);
            var cosine = (before.X * after.X) + (before.Y * after.Y);
            var miter = 1 / Math.Sqrt(Math.Max(0, (1 + cosine) / 2));
            AddPolygon(_pen.Join == LineJoin.Miter && miter <= _pen.MiterLimit
                ? [corner, corner + first, corner + ((first + second) * (1 / (1 + cosine))), corner + second]
                : [corner, corner + first, corner + second]);
        }

        /// <summary>Lets the edge of the stroke turn with the path, as it does inside a curve and in a round join.</summary>
        private void AddTurn(PointD center, VectorD before, VectorD after)
        {
            if (before != after)
            {
                var side = Cross(before, after) > 0 ? -1 : 1;
                var cosine = (before.X * after.X) + (before.Y * after.Y);
                AddFan(center, Across(before) * side, Math.Acos(Math.Clamp(cosine, -1, 1)) * -side);
            }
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
            var steps = 1 + (int)(Math.Abs(angle) / _fanStep);
            AddPolygon([center, .. Enumerable.Range(0, steps + 1).Select(step =>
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
            var total = pattern.Sum();
            if (!double.IsFinite(total))
            {
                throw new InvalidOperationException("The dashes are too long to add up.");
            }

            var left = _pen.DashPhase % total;
            left += left < 0 ? total : 0;
            var index = 0;
            while (left > _sliver && left >= pattern[index] - _sliver)
            {
                left -= pattern[index];
                index = (index + 1) % pattern.Length;
            }

            left = pattern[index] - Math.Max(left, 0);
            var startsWithDash = index % 2 == 0;
            var nodes = contour.Nodes;
            var count = nodes.Count;
            if (count == 1)
            {
                if (startsWithDash)
                {
                    AddDot(nodes[0].Point, new(1, 0));
                }

                return;
            }

            var sides = contour.IsClosed ? count : count - 1;
            var around = Enumerable.Range(0, sides).Sum(i => (nodes[(i + 1) % count].Point - nodes[i].Point).Length);
            if (around / total > MostRepeats)
            {
                throw new InvalidOperationException($"The dashes repeat more than {MostRepeats} times in one contour.");
            }

            var dashes = new List<(List<Node> Nodes, VectorD End)>();
            var dash = new List<Node> { nodes[0] };
            var direction = new VectorD(1, 0);
            for (var i = 0; i < sides; i++)
            {
                var (start, end) = (nodes[i], nodes[(i + 1) % count]);
                var length = (end.Point - start.Point).Length;
                var done = 0.0;
                direction = Direction(start.Point, end.Point);
                while (done < length && left <= length - done + _sliver)
                {
                    // Rounding can put the end of a dash or gap just before or after the end of the line.
                    done = left < length - done - _sliver ? done + left : length;
                    var at = done < length ? new(start.Point + (direction * done), IsCorner: true) : end;
                    EndDash(at);
                    index = (index + 1) % pattern.Length;
                    left = pattern[index];
                    dash = [at];
                }

                left -= length - done;
                Extend(end);
            }

            // A dash that starts exactly at the end of the contour is not part of it. A gap that starts there follows a
            // dash that ends there. With no length the gap is already over, and Chromium leaves the two dashes apart.
            var isInDash = index % 2 == 0;
            var endsWithDash = isInDash ? dash.Count > 1 : dash.Count == 1 && left > _sliver;
            if (isInDash && endsWithDash)
            {
                EndDash(dash[^1]);
            }

            if (contour.IsClosed && startsWithDash && endsWithDash)
            {
                // The last dash runs on into the first one, as it does in Chromium.
                var last = dashes[^1].Nodes;
                dashes.RemoveAt(dashes.Count - 1);
                if (dashes.Count == 0)
                {
                    AddLine(nodes, isClosed: true);
                    return;
                }

                dashes[0] = ([.. last, .. dashes[0].Nodes.Skip(1)], dashes[0].End);
            }

            foreach (var (parts, end) in dashes)
            {
                if (parts.Count == 1)
                {
                    AddDot(parts[0].Point, end);
                }
                else
                {
                    AddLine(parts, isClosed: false);
                }
            }

            void Extend(Node node)
            {
                if (node.Point != dash[^1].Point)
                {
                    dash.Add(node);
                }
            }

            void EndDash(Node node)
            {
                // Every second length is a gap.
                if (index % 2 == 0)
                {
                    Extend(node);
                    dashes.Add((dash, direction));
                }
            }
        }
    }
}
