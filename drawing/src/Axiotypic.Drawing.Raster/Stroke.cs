// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing.Raster;

/// <summary>Expands a stroke in path coordinates, before any shear or nonuniform scale.</summary>
internal sealed class Stroke(Shape shape, Pen pen, Affine2D transform, WorkLimit limit, bool whole = false)
{
    private const int MaximumVertices = 500_000;
    private const int MaximumFanEdges = 65_536;
    private const int MaximumDashBoundaries = 1_000_000;

    private readonly List<Vertex> _vertices = [];
    private readonly double _radius = pen.Width / 2;
    // A short segment can still be visible after a large or nonuniform scale.
    private readonly double _sliver = Math.Min(pen.Width * 1e-9, Shape.Tolerance / Stretch(transform, 1));

    // The sagitta of a chord is at most radius * angle² / 8. Bound the device radius for any direction.
    private readonly double _angle = MaximumAngle(transform, pen.Width);

    // No direction across the path brings half the pen to fewer pixels than this.
    private readonly double _narrowest = pen.Width / 2 * Narrowest(transform);

    internal int Count => _vertices.Count;

    internal void Start(PointD start)
    {
        _vertices.Clear();
        _vertices.Add(new(start, true));
    }

    internal void Line(PointD end, bool corner)
    {
        limit.Step();
        if ((end - _vertices[^1].Point).Length > _sliver)
        {
            if (Count >= MaximumVertices)
            {
                throw new RasterizationException(
                    RasterizationFailureReason.TooManyVertices, MaximumVertices, "A stroke has more than 500,000 vertices in one contour.");
            }

            _vertices.Add(new(end, corner));
        }
    }

    internal void Tangents(int first, PointD a, PointD b, PointD c, PointD d)
    {
        if (Count > first)
        {
            _vertices[first - 1] = _vertices[first - 1] with { After = Unit((a != b ? b : a != c ? c : d) - a) };
            _vertices[^1] = _vertices[^1] with { Before = Unit(d - (d != c ? c : d != b ? b : a)) };
        }
    }

    internal void Finish(bool closed)
    {
        if (closed && Count > 1 && (_vertices[0].Point - _vertices[^1].Point).Length <= _sliver)
        {
            _vertices[0] = _vertices[0] with { Before = _vertices[^1].Before };
            _vertices.RemoveAt(Count - 1);
        }

        if (pen.Dashes.IsEmpty)
        {
            Draw(_vertices, closed, new(1, 0));
        }
        else
        {
            Dash(closed);
        }
    }

    /// <summary>Outlines the corner of a miter join. The length is that of the spike along the sum of both sides.</summary>
    internal static void Miter<T>(T outline, PointD center, VectorD start, VectorD end, double length)
        where T : IOutline
    {
        var tip = center + ((start + end) * length);
        outline.Add(center + end, center);
        outline.Add(center, center + start);
        outline.Add(center + start, tip);
        outline.Add(tip, center + end);
    }

    /// <summary>Outlines a sector, or a triangle if there are fewer than two steps.</summary>
    internal static void Fan<T>(T outline, PointD center, VectorD start, VectorD end, double angle, int steps)
        where T : IOutline
    {
        outline.Add(center, center + start);
        Arc(outline, center, start, end, angle, steps);
        outline.Add(center + end, center);
    }

    private static void Arc<T>(T outline, PointD center, VectorD start, VectorD end, double angle, int steps)
        where T : IOutline
    {
        var last = center + start;
        for (var i = 1; i < steps; i++)
        {
            var (sin, cos) = Math.SinCos(angle * i / steps);
            var next = center + new VectorD((start.X * cos) - (start.Y * sin), (start.X * sin) + (start.Y * cos));
            outline.Add(last, next);
            last = next;
        }

        outline.Add(last, center + end);
    }

    private static double Stretch(Affine2D transform, double length)
    {
        // The sum of the axis lengths can overflow even when the transformed pen is only a few pixels wide.
        return double.Hypot(length * transform.M11, length * transform.M12)
            + double.Hypot(length * transform.M21, length * transform.M22);
    }

    private static double Narrowest(Affine2D transform)
    {
        // Divide before multiplying so that the determinant cannot overflow.
        var stretch = Stretch(transform, 1);
        return Math.Abs((transform.M11 * (transform.M22 / stretch)) - (transform.M12 * (transform.M21 / stretch)));
    }

    private static double MaximumAngle(Affine2D transform, double width)
    {
        return Math.Min(Math.PI / 4, Math.Sqrt(16 * Shape.Tolerance / Stretch(transform, width)));
    }

    private static VectorD Unit(VectorD delta)
    {
        var length = delta.Length;
        if (!double.IsNormal(length))
        {
            // A diagonal can have an infinite or poorly rounded subnormal length and still have a direction.
            var scale = Math.Max(Math.Abs(delta.X), Math.Abs(delta.Y));
            delta = new(delta.X / scale, delta.Y / scale);
            length = delta.Length;
        }

        return new(delta.X / length, delta.Y / length);
    }

    private VectorD Normal(VectorD direction)
    {
        return new(-direction.Y * _radius, direction.X * _radius);
    }

    private void Draw(List<Vertex> vertices, bool closed, VectorD direction)
    {
        if (vertices.Count == 1)
        {
            Cap(vertices[0].Point, -direction);
            Cap(vertices[0].Point, direction);
            return;
        }

        var last = vertices.Count - 1;
        var previous = closed ? Unit(vertices[0].Point - vertices[last].Point) : default;
        for (var i = 0; i <= last; i++)
        {
            var vertex = vertices[i];
            var point = vertex.Point;
            var next = vertices[i == last ? 0 : i + 1].Point;
            var arriving = vertex.Before ?? previous;
            if (i == last && !closed)
            {
                End(point, Normal(previous));
                Join(point, previous, arriving, LineJoin.Round);
                Cap(point, arriving);
                break;
            }

            var along = Unit(next - point);
            var leaving = vertex.After ?? along;
            if (!whole && shape.Parts is null && (i > 0 || closed) && (!vertex.Corner || arriving == leaving)
                && CanBend(vertices[i == 0 ? last : i - 1].Point, point, next, previous, arriving, leaving, along))
            {
                Bend(point, previous, arriving, leaving, along);
                Sides(point, next, Normal(along));
                previous = along;
                continue;
            }

            if (i > 0 || closed)
            {
                End(point, Normal(previous));
                Join(point, previous, arriving, LineJoin.Round);
            }

            if (i == 0 && !closed)
            {
                Cap(point, -leaving);
            }
            else
            {
                Join(point, arriving, leaving, vertex.Corner ? pen.Join : LineJoin.Round);
            }

            Join(point, leaving, along, LineJoin.Round);
            End(point, -Normal(along));
            Sides(point, next, Normal(along));
            previous = along;
        }
    }

    // Each segment is a bar. Draw its two sides here, and its ends where it meets its neighbors.
    private void Sides(PointD a, PointD b, VectorD normal)
    {
        if (shape.Parts is { } parts)
        {
            // A part holds the whole bar.
            parts.AddBar(a, b, normal);
            return;
        }

        shape.Add(a - normal, b - normal);
        shape.Add(b + normal, a + normal);
    }

    private void End(PointD center, VectorD normal)
    {
        if (shape.Parts is null)
        {
            shape.Add(center - normal, center);
            shape.Add(center, center + normal);
        }
    }

    /// <summary>Decides whether <see cref="Bend"/> covers the same samples as the ends of two bars and the joins between them.</summary>
    /// <remarks>
    /// The bars overlap on the inner side of the turn, and <see cref="Bend"/> takes one from the winding in a triangle
    /// there. Nothing changes if both bars cover the triangle and no other triangle needs the same part of either bar.
    /// So each triangle stays within its half of each bar. Its corners must also lie inside the bars by much more than
    /// the coordinates and crossings can round. The joins must all turn the same way, or they would not share one inner side.
    /// </remarks>
    private bool CanBend(
        PointD before, PointD center, PointD after, VectorD previous, VectorD arriving, VectorD leaving, VectorD along)
    {
        const double Half = 0.495;
        const double Rounding = 1e-9;
        var cross = Cross(previous, along);
        var dot = Dot(previous, along);

        // The crossings of a long side round by more than the vertex where it ends, so include all three points.
        var size = Math.Max(Size(center), Math.Max(Size(before), Size(after)));
        return dot > 0
            && TurnsWith(previous, arriving, cross) && TurnsWith(arriving, leaving, cross) && TurnsWith(leaving, along, cross)
            && _radius * Math.Abs(cross) < Half * Math.Min((center - before).Length, (after - center).Length)
            && (1 - dot) * _narrowest > Rounding * (1 + size);

        // A distant point can come back to the page. Its pixel is then small, but it was rounded at the size of the terms.
        double Size(PointD point)
        {
            return Math.Abs(point.X * transform.M11) + Math.Abs(point.Y * transform.M21) + Math.Abs(transform.OffsetX)
                + Math.Abs(point.X * transform.M12) + Math.Abs(point.Y * transform.M22) + Math.Abs(transform.OffsetY);
        }
    }

    // A flattened curve has many vertices. Without the edges that meet at each one, a scanline crosses only the two sides.
    private void Bend(PointD center, VectorD previous, VectorD arriving, VectorD leaving, VectorD along)
    {
        Outside(previous, arriving);
        Outside(arriving, leaving);
        Outside(leaving, along);
        var (start, end) = Turn(previous, along);
        shape.Add(center - end, center - start);

        void Outside(VectorD before, VectorD after)
        {
            if (before != after)
            {
                var (first, last) = Turn(before, after);
                var angle = Angle(before, after);
                Arc(shape, center, first, last, angle, Steps(angle));
            }
        }
    }

    private static double Cross(VectorD a, VectorD b) => (a.X * b.Y) - (a.Y * b.X);

    private static double Dot(VectorD a, VectorD b) => (a.X * b.X) + (a.Y * b.Y);

    private static bool TurnsWith(VectorD before, VectorD after, double cross)
    {
        return before == after || Cross(before, after) * cross > 0;
    }

    private void Bar(PointD a, PointD b, VectorD normal)
    {
        if (shape.Parts is { } parts)
        {
            parts.AddBar(a, b, normal);
        }
        else
        {
            shape.Polygon([a - normal, b - normal, b, b + normal, a + normal, a]);
        }
    }

    private void Cap(PointD center, VectorD outward)
    {
        var normal = Normal(outward);
        if (pen.Cap == LineCap.Round)
        {
            Fan(center, -normal, normal, Math.PI);
        }
        else if (pen.Cap == LineCap.Square)
        {
            Bar(center, center + (outward * _radius), normal);
        }
    }

    private void Join(PointD center, VectorD before, VectorD after, LineJoin join)
    {
        if (before == after)
        {
            return;
        }

        var dot = Dot(before, after);
        var (a, b) = Turn(before, after);
        if (join == LineJoin.Round)
        {
            Fan(center, a, b, Angle(before, after));
        }
        else if (join == LineJoin.Miter && 1 / Math.Sqrt(Math.Max(0, (1 + dot) / 2)) <= pen.MiterLimit)
        {
            var length = 1 / (1 + dot);
            if (shape.Parts is { } parts)
            {
                parts.AddMiter(center, a, b, length);
            }
            else
            {
                Miter(shape, center, a, b, length);
            }
        }
        else
        {
            Fan(center, a, b, 0);
        }
    }

    /// <summary>Gets the two ends of the outer side of a turn, in the order that winds the same way as a bar.</summary>
    private (VectorD Start, VectorD End) Turn(VectorD before, VectorD after)
    {
        return Cross(before, after) >= 0 ? (-Normal(before), -Normal(after)) : (Normal(after), Normal(before));
    }

    private static double Angle(VectorD before, VectorD after)
    {
        return Math.Atan2(Math.Abs(Cross(before, after)), Dot(before, after));
    }

    private void Fan(PointD center, VectorD start, VectorD end, double angle)
    {
        var steps = Steps(angle);
        if (shape.Parts is { } parts)
        {
            parts.AddFan(center, start, end, angle, steps);
        }
        else
        {
            Fan(shape, center, start, end, angle, steps);
        }
    }

    private int Steps(double angle)
    {
        var steps = Math.Ceiling(angle / _angle);
        return steps <= MaximumFanEdges
            ? (int)steps
            : throw new RasterizationException(
                RasterizationFailureReason.PenTooWide, MaximumFanEdges, "A rounded corner needs too many edges.");
    }

    private void Dash(bool closed)
    {
        var pattern = pen.Dashes;
        var cycle = pen.DashCycle;
        if (!double.IsFinite(cycle))
        {
            throw new RasterizationException(
                RasterizationFailureReason.DashPatternTooLong, null, "The dash cycle is too long.");
        }

        var boundaries = 0;
        var isDash = true;
        var index = 0;
        var left = pattern[0];
        var correction = 0.0;
        Seek(pen.DashPhase % cycle);
        if (Count == 1)
        {
            if (isDash)
            {
                Draw(_vertices, false, new(1, 0));
            }

            return;
        }

        // Delay the first dash of a closed contour until we know whether it runs through the closing join.
        List<Vertex>? first = null;
        var atStart = isDash;
        var run = new List<Vertex> { _vertices[0] };
        var sides = closed ? Count : Count - 1;
        for (var i = 0; i < sides; i++)
        {
            var start = _vertices[i].Point;
            var end = _vertices[(i + 1) % Count];
            var delta = end.Point - start;
            var length = Finite.Result(delta.Length);
            var along = Unit(delta);
            var done = 0.0;
            while (done < length)
            {
                var next = Pen.AddDashDistance(done, left, ref correction);
                if (left > 0 && next <= done)
                {
                    throw new RasterizationException(
                        RasterizationFailureReason.DashesTooShort, null, "The dash is too short to advance along the path.");
                }

                var boundary = next <= length;
                var atEnd = next >= length;
                var at = atEnd ? end : new Vertex(start + (along * next), true);
                if (isDash && at.Point != run[^1].Point)
                {
                    run.Add(at);
                }

                var final = atEnd && i + 1 == sides;
                if ((boundary || final) && isDash)
                {
                    var connects = final && closed && (!boundary || pattern[Next()] > 0);
                    if (connects && first is not null)
                    {
                        run[^1] = _vertices[0];
                        for (var j = 1; j < first.Count; j++)
                        {
                            run.Add(first[j]);
                        }
                    }

                    if (!final && closed && atStart)
                    {
                        first = run;
                        run = [];
                    }
                    else
                    {
                        if (connects && atStart)
                        {
                            Draw(_vertices, true, along);
                        }
                        else
                        {
                            Draw(run, false, along);
                        }

                        if (connects)
                        {
                            first = null;
                        }
                    }
                }

                if (boundary)
                {
                    done = next;
                    if (atEnd)
                    {
                        correction = 0;
                    }

                    Advance();
                    atStart = false;
                    run.Clear();
                    run.Add(at);
                }
                else
                {
                    left = Remaining(done, next, length);
                    break;
                }
            }
        }

        if (first is not null)
        {
            Draw(first, false, Unit(_vertices[1].Point - _vertices[0].Point));
        }

        // The boundary can lie beyond the largest double even though the part left fits.
        double Remaining(double done, double next, double length)
        {
            return double.IsFinite(next)
                ? Pen.AddDashDistance(next, -length, ref correction)
                : Pen.AddDashDistance(left, done - length, ref correction);
        }

        void Seek(double phase)
        {
            if (phase == 0)
            {
                return;
            }

            // Adding a short negative phase to a long cycle can erase it. Count back from the end instead.
            var backward = phase < 0;
            if (backward)
            {
                Advance(backward: true);
            }

            var distance = Math.Abs(phase);
            var done = 0.0;
            while (true)
            {
                var previous = correction;
                var next = Pen.AddDashDistance(done, left, ref correction);
                // A rounded boundary can coincide with the phase while the exact one lies on either side.
                if (next > distance || (next == distance && correction > 0))
                {
                    if (backward)
                    {
                        // The part still to draw runs from the phase back to the previous boundary.
                        correction = -previous;
                        left = Pen.AddDashDistance(distance, -done, ref correction);
                    }
                    else
                    {
                        left = Remaining(done, next, distance);
                    }

                    return;
                }

                if (next == distance && correction == 0)
                {
                    break;
                }

                done = next;
                Advance(backward);
            }

            // At a boundary, start with any zero-length dashes there so their caps are drawn.
            if (!backward)
            {
                Advance();
            }
            else
            {
                while (pattern[Previous()] == 0)
                {
                    Advance(backward: true);
                }
            }
        }

        int Previous() => index == 0 ? pattern.Length - 1 : index - 1;

        int Next() => index + 1 == pattern.Length ? 0 : index + 1;

        void Advance(bool backward = false)
        {
            limit.Step();
            if (++boundaries > MaximumDashBoundaries)
            {
                throw new RasterizationException(
                    RasterizationFailureReason.TooManyDashBoundaries, MaximumDashBoundaries, "A contour has more than one million dash boundaries.");
            }

            // An odd pattern swaps dashes and gaps on each pass.
            isDash = !isDash;
            index = backward ? Previous() : Next();
            left = pattern[index];
        }
    }

    private readonly record struct Vertex(PointD Point, bool Corner, VectorD? Before = null, VectorD? After = null);
}
