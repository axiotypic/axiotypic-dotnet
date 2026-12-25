// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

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
        if (pen.Color.A == 0 || pen.Width == 0 || path.Bounds is not { } bounds)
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
        reach = MultiplyUp(pen.Width / 2, reach);
        return RectD.FromCorners(
            new(AddDown(bounds.X, -reach), AddDown(bounds.Y, -reach)),
            new(AddUp(bounds.Right, reach), AddUp(bounds.Bottom, reach)));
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
            new(AddDown(left, one.X), AddDown(top, one.Y)),
            new(AddUp(right, one.Right), AddUp(bottom, one.Bottom)));
    }

    internal static RectD? OfNested(Picture picture, Affine2D transform, RectD? clip)
    {
        var visible = picture.InkBounds is { } ink && clip is { } window ? Intersect(ink, window) : picture.InkBounds;
        if (visible is not { } area)
        {
            return null;
        }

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

    private static RectD? Intersect(RectD first, RectD second)
    {
        var (left, top) = (Math.Max(first.X, second.X), Math.Max(first.Y, second.Y));
        var (right, bottom) = (Math.Min(first.Right, second.Right), Math.Min(first.Bottom, second.Bottom));
        return left < right && top < bottom ? RectD.FromCorners(new(left, top), new(right, bottom)) : null;
    }

    /// <summary>Finds the smallest and largest <c>x * fromX + y * fromY + offset</c> in a rectangle.</summary>
    private static (double Low, double High) Range(RectD area, double fromX, double fromY, double offset)
    {
        var low = AddDown(
            Math.Min(MultiplyDown(area.X, fromX), MultiplyDown(area.Right, fromX)),
            Math.Min(MultiplyDown(area.Y, fromY), MultiplyDown(area.Bottom, fromY)));
        var high = AddUp(
            Math.Max(MultiplyUp(area.X, fromX), MultiplyUp(area.Right, fromX)),
            Math.Max(MultiplyUp(area.Y, fromY), MultiplyUp(area.Bottom, fromY)));
        return (AddDown(low, offset), AddUp(high, offset));
    }

    /// <summary>Says whether a test holds for the points of any contour, including its control points.</summary>
    private static bool AnyContour(Path2D path, Func<ReadOnlySpan<PointD>, bool> test)
    {
        var points = path.Points;
        var count = 0;
        foreach (var command in path.Commands)
        {
            if (command == PathCommand.Move && count > 0)
            {
                if (test(points[..count]))
                {
                    return true;
                }

                points = points[count..];
                count = 0;
            }

            count += command switch
            {
                PathCommand.Move or PathCommand.Line => 1,
                PathCommand.Quadratic => 2,
                PathCommand.Cubic => 3,
                PathCommand.Close or _ => 0,
            };
        }

        return count > 0 && test(points);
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
        var (first, second) = ((b.X - a.X) * (c.Y - a.Y), (b.Y - a.Y) * (c.X - a.X));
        var sum = Math.Abs(first) + Math.Abs(second);
        if (sum > 1e-280 && Math.Abs(first - second) > 4e-16 * sum)
        {
            return false;
        }

        // Doubles could round a thin shape to a line, and a transform can make a thin shape wide. Whole numbers do not
        // round.
        var (x, y) = (ToWhole(a.X), ToWhole(a.Y));
        return (ToWhole(b.X) - x) * (ToWhole(c.Y) - y) == (ToWhole(b.Y) - y) * (ToWhole(c.X) - x);
    }

    /// <summary>Multiplies a double by 2 to the power 1074, which makes any double a whole number.</summary>
    private static BigInteger ToWhole(double value)
    {
        var bits = BitConverter.DoubleToInt64Bits(Math.Abs(value));
        var exponent = (int)(bits >> 52);
        var digits = bits & ((1L << 52) - 1);

        // Every double has a leading 1 that is not stored, except the smallest ones, whose exponent is zero.
        var whole = exponent == 0 ? digits : new BigInteger(digits | (1L << 52)) << (exponent - 1);
        return value < 0 ? -whole : whole;
    }

    private static double AddDown(double first, double second)
    {
        var sum = first + second;
        return Finite.Result(LostInSum(first, second, sum) < 0 ? Math.BitDecrement(sum) : sum);
    }

    private static double AddUp(double first, double second)
    {
        var sum = first + second;
        return Finite.Result(LostInSum(first, second, sum) > 0 ? Math.BitIncrement(sum) : sum);
    }

    private static double MultiplyDown(double first, double second)
    {
        var product = first * second;
        return Finite.Result(
            Math.FusedMultiplyAdd(first, second, -product) < 0 ? Math.BitDecrement(product) : product);
    }

    private static double MultiplyUp(double first, double second)
    {
        var product = first * second;
        return Finite.Result(
            Math.FusedMultiplyAdd(first, second, -product) > 0 ? Math.BitIncrement(product) : product);
    }

    /// <summary>Finds exactly what rounding took from a sum. This is Knuth's two-sum method.</summary>
    private static double LostInSum(double first, double second, double sum)
    {
        var addedToFirst = sum - first;
        return first - (sum - addedToFirst) + (second - addedToFirst);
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
