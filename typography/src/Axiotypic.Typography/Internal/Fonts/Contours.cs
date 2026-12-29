// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Typography.Internal.Fonts;

/// <summary>Turns the points of a glyph into lines and curves.</summary>
internal static class Contours
{
    /// <summary>
    /// Makes an outline. Each contour runs from the point after the last one to the point that <paramref name="ends"/>
    /// names.
    /// </summary>
    public static GlyphOutline ToOutline(ReadOnlySpan<Point> points, ReadOnlySpan<int> ends)
    {
        var segments = ImmutableArray.CreateBuilder<OutlineSegment>(SegmentCount(points, ends));
        var start = 0;
        foreach (var end in ends)
        {
            Add(points[start..(end + 1)], segments);
            start = end + 1;
        }

        return new GlyphOutline(segments.MoveToImmutable());
    }

    // Count first to avoid copying the finished outline. Each contour has a move and a close. Each control point
    // adds a curve. Each run of on-curve points starts with the move or the end of a curve, then adds only lines.
    private static int SegmentCount(ReadOnlySpan<Point> points, ReadOnlySpan<int> ends)
    {
        var count = 2 * ends.Length;
        var at = 0;
        foreach (var end in ends)
        {
            var previousOnCurve = false;
            for (; at <= end; at++)
            {
                var onCurve = points[at].IsOnCurve;
                if (!onCurve || previousOnCurve)
                {
                    count++;
                }

                previousOnCurve = onCurve;
            }
        }

        return count;
    }

    private static void Add(ReadOnlySpan<Point> points, ImmutableArray<OutlineSegment>.Builder segments)
    {
        // Start at a point on the curve. With none, start halfway between the last control point and the first.
        var first = 0;
        while (first < points.Length && !points[first].IsOnCurve)
        {
            first++;
        }

        var hasStart = first < points.Length;
        var start = hasStart ? points[first] : Middle(points[^1], points[0]);
        var next = hasStart ? first + 1 : 0;
        var count = hasStart ? points.Length - 1 : points.Length;

        segments.Add(new(OutlineSegmentKind.Move, start.X, start.Y, 0, 0, 0, 0));
        Point? control = null;
        for (var i = 0; i < count; i++)
        {
            var point = points[(next + i) % points.Length];
            if (control is { } waiting)
            {
                // Two control points in a row have a point on the curve halfway between them, which the font leaves out.
                segments.Add(Curve(waiting, point.IsOnCurve ? point : Middle(waiting, point)));
            }
            else if (point.IsOnCurve)
            {
                segments.Add(new(OutlineSegmentKind.Line, point.X, point.Y, 0, 0, 0, 0));
            }

            control = point.IsOnCurve ? null : point;
        }

        if (control is { } left)
        {
            segments.Add(Curve(left, start));
        }

        segments.Add(new(OutlineSegmentKind.Close, start.X, start.Y, 0, 0, 0, 0));
    }

    private static OutlineSegment Curve(Point control, Point end)
    {
        return new(OutlineSegmentKind.Quadratic, end.X, end.Y, control.X, control.Y, 0, 0);
    }

    private static Point Middle(Point a, Point b)
    {
        return new((a.X + b.X) / 2, (a.Y + b.Y) / 2, true);
    }
}
