// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing;

/// <summary>Finds a rectangle that holds everything an operation paints, or no value when it paints nothing.</summary>
/// <remarks>
/// Far from the origin, doubles can be further apart than a mark is wide. Sums and products that are not exact are
/// therefore rounded outwards, so that a mark never loses its width.
/// </remarks>
internal static class Ink
{
    /// <summary>Finds the ink of a fill.</summary>
    /// <remarks>
    /// A contour whose points are all in line encloses nothing, so a path of only those has no ink. This does not look
    /// for contours that go back over themselves or cancel each other out. Those have bounds but paint nothing.
    /// </remarks>
    internal static RectD? OfFill(Path2D path, Rgba32 color)
    {
        return color.A > 0 && AnyContour(path, LeavesItsLine) ? path.Bounds : null;
    }

    internal static RectD? OfStroke(Path2D path, Pen pen)
    {
        if (!pen.IsVisible || path.Bounds is not { } bounds)
        {
            return null;
        }

        // A dot has no direction to draw in, so it shows only as a cap.
        if (pen.Cap == LineCap.Butt && !AnyContour(path, HasLength))
        {
            return null;
        }

        // This allows for the longest corner that the limit permits and does not measure the angles. Where points are
        // close together, a writer that rounds them can change an angle, so a measured corner could be too short.
        var reach = Math.Max(
            pen.Cap == LineCap.Square ? Math.Sqrt(2) : 1,
            pen.Join == LineJoin.Miter && HasCorner(path) ? pen.MiterLimit : 1);
        // Halving the width first would round the thinnest stroke to zero.
        reach = Outward.MultiplyUp(pen.Width, reach / 2);
        return RectD.FromCorners(
            new(Outward.AddDown(bounds.X, -reach), Outward.AddDown(bounds.Y, -reach)),
            new(Outward.AddUp(bounds.Right, reach), Outward.AddUp(bounds.Bottom, reach)));
    }

    /// <summary>Finds the ink of copies of a shape, given the ink of one at the origin.</summary>
    internal static RectD? OfCopies(RectD? ink, ReadOnlySpan<PointD> positions)
    {
        if (ink is not { } one || positions.IsEmpty)
        {
            return null;
        }

        var (left, top, right, bottom) = (positions[0].X, positions[0].Y, positions[0].X, positions[0].Y);
        foreach (var position in positions)
        {
            left = Math.Min(left, position.X);
            top = Math.Min(top, position.Y);
            right = Math.Max(right, position.X);
            bottom = Math.Max(bottom, position.Y);
        }

        return RectD.FromCorners(
            new(Outward.AddDown(left, one.X), Outward.AddDown(top, one.Y)),
            new(Outward.AddUp(right, one.Right), Outward.AddUp(bottom, one.Bottom)));
    }

    internal static RectD? OfNested(Picture picture, Affine2D transform, RectD? clip)
    {
        var visible = picture.InkBounds is { } ink && clip is { } window ? Intersect(ink, window) : picture.InkBounds;
        if (visible is not { } area)
        {
            return null;
        }

        return Transform(area, transform);
    }

    /// <summary>Finds a rectangle that holds a transformed one.</summary>
    internal static RectD Transform(RectD area, Affine2D transform)
    {
        var (left, right) = Range(area, transform.M11, transform.M21, transform.OffsetX);
        var (top, bottom) = Range(area, transform.M12, transform.M22, transform.OffsetY);
        return RectD.FromCorners(new(left, top), new(right, bottom));
    }

    internal static RectD? Union(RectD? first, RectD? second)
    {
        return first is not { } a ? second
            : second is not { } b ? first
            : RectD.FromCorners(
                new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)),
                new(Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom)));
    }

    /// <summary>Finds where two rectangles overlap, or no value if they do not.</summary>
    internal static RectD? Intersect(RectD first, RectD second)
    {
        var (left, top) = (Math.Max(first.X, second.X), Math.Max(first.Y, second.Y));
        var (right, bottom) = (Math.Min(first.Right, second.Right), Math.Min(first.Bottom, second.Bottom));
        return left < right && top < bottom ? RectD.FromCorners(new(left, top), new(right, bottom)) : null;
    }

    /// <summary>Finds the smallest and largest <c>x * fromX + y * fromY + offset</c> in a rectangle.</summary>
    private static (double Low, double High) Range(RectD area, double fromX, double fromY, double offset)
    {
        // A negative factor reverses the two ends. Only two opposite corners can set the range.
        var (x0, x1) = fromX < 0 ? (area.Right, area.X) : (area.X, area.Right);
        var (y0, y1) = fromY < 0 ? (area.Bottom, area.Y) : (area.Y, area.Bottom);
        var low = Outward.AddDown(Outward.MultiplyDown(x0, fromX), Outward.MultiplyDown(y0, fromY));
        var high = Outward.AddUp(Outward.MultiplyUp(x1, fromX), Outward.MultiplyUp(y1, fromY));
        return (Outward.AddDown(low, offset), Outward.AddUp(high, offset));
    }

    /// <summary>Says whether a test holds for the points of any contour, including its control points.</summary>
    private static bool AnyContour(Path2D path, Func<ReadOnlySpan<PointD>, bool> test)
    {
        var commands = path.Commands;
        var points = path.Points;
        while (!commands.IsEmpty)
        {
            // The last contour (often the only one) takes all remaining points. A long polyline needs no count.
            var next = commands[1..].IndexOf(PathCommand.Move) + 1;
            if (next == 0)
            {
                return test(points);
            }

            var count = 0;
            foreach (var command in commands[..next])
            {
                count += command.PointCount();
            }

            if (test(points[..count]))
            {
                return true;
            }

            commands = commands[next..];
            points = points[count..];
        }

        return false;
    }

    private static bool HasLength(ReadOnlySpan<PointD> contour)
    {
        return contour.ContainsAnyExcept(contour[0]);
    }

    /// <summary>Says whether the points of a contour are not all on one straight line.</summary>
    /// <remarks>A curve stays on a line when its ends and control points are on it.</remarks>
    private static bool LeavesItsLine(ReadOnlySpan<PointD> contour)
    {
        var start = contour[0];
        var next = contour.IndexOfAnyExcept(start);
        if (next < 0)
        {
            return false;
        }

        var second = contour[next];
        foreach (var point in contour[(next + 1)..])
        {
            if (!AreInLine(start, second, point))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Says whether three points are exactly in line.</summary>
    private static bool AreInLine(PointD a, PointD b, PointD c)
    {
        if ((a.X == b.X && a.X == c.X) || (a.Y == b.Y && a.Y == c.Y))
        {
            return true;
        }

        // Each product takes three steps, and each step can lose 2^-53 of it. So the difference is off by less than 4e-16 of
        // the sum, and a larger one is not zero. This is the first test of Shewchuk's orient2d,
        // https://doi.org/10.1007/PL00009321. A tiny product can lose more than that, and an infinite one decides nothing.
        var (bx, by) = (b.X - a.X, b.Y - a.Y);
        var (cx, cy) = (c.X - a.X, c.Y - a.Y);
        var (first, second) = (bx * cy, by * cx);
        var sum = Math.Abs(first) + Math.Abs(second);
        if (sum > 1e-280 && double.IsFinite(sum))
        {
            if (Math.Abs(first - second) > 4e-16 * sum)
            {
                return false;
            }

            // When the differences are exact, each product and its rounding error give every bit. At this
            // scale even the last of the 106 product bits fits. This avoids large integers along a straight line.
            if (first == second
                && Outward.LostInSum(b.X, -a.X, bx) == 0 && Outward.LostInSum(b.Y, -a.Y, by) == 0
                && Outward.LostInSum(c.X, -a.X, cx) == 0 && Outward.LostInSum(c.Y, -a.Y, cy) == 0)
            {
                return Math.FusedMultiplyAdd(bx, cy, -first) == Math.FusedMultiplyAdd(by, cx, -second);
            }
        }

        // Doubles could round a thin shape to a line, and a transform can make a thin shape wide. Whole numbers do not
        // round.
        var (x, y) = (Outward.ToWhole(a.X), Outward.ToWhole(a.Y));
        return (Outward.ToWhole(b.X) - x) * (Outward.ToWhole(c.Y) - y)
            == (Outward.ToWhole(b.Y) - y) * (Outward.ToWhole(c.X) - x);
    }

    /// <summary>Says whether any line or curve carries on into another, or back to its start.</summary>
    private static bool HasCorner(Path2D path)
    {
        var isDrawing = false;
        foreach (var command in path.Commands)
        {
            if (isDrawing && command != PathCommand.Move)
            {
                return true;
            }

            isDrawing = command is not (PathCommand.Move or PathCommand.Close);
        }

        return false;
    }
}
