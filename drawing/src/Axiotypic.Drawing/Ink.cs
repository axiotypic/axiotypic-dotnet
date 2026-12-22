// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing;

/// <summary>Finds a rectangle that holds everything an operation paints, or no value when it paints nothing.</summary>
internal static class Ink
{
    internal static RectD? OfFill(Path2D path, Rgba32 color)
    {
        return color.A > 0 && path.Bounds is { Width: > 0, Height: > 0 } bounds ? bounds : null;
    }

    internal static RectD? OfStroke(Path2D path, Pen pen)
    {
        if (pen.Color.A == 0 || pen.Width == 0 || path.Bounds is not { } bounds)
        {
            return null;
        }

        // A dot has no direction to draw in, so it shows only as a cap.
        if (pen.Cap == LineCap.Butt && bounds is { Width: 0, Height: 0 })
        {
            return null;
        }

        // This allows for the longest corner that the limit permits and does not measure the angles. Where points are
        // close together, a writer that rounds them can change an angle, so a measured corner could be too short.
        var reach = Math.Max(
            pen.Cap == LineCap.Square ? Math.Sqrt(2) : 1,
            pen.Join == LineJoin.Miter && HasCorner(path) ? pen.MiterLimit : 1);
        reach = Finite.Result(pen.Width / 2 * reach);
        var margin = new VectorD(reach, reach);
        return RectD.FromCorners(TopLeft(bounds) - margin, BottomRight(bounds) + margin);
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
            new PointD(left, top) + new VectorD(one.X, one.Y),
            new PointD(right, bottom) + new VectorD(one.Right, one.Bottom));
    }

    internal static RectD? OfNested(Picture picture, Affine2D transform, RectD? clip)
    {
        var visible = picture.InkBounds is { } ink && clip is { } window ? Intersect(ink, window) : picture.InkBounds;
        if (visible is not { } area)
        {
            return null;
        }

        var a = transform.Transform(TopLeft(area));
        var b = transform.Transform(new PointD(area.Right, area.Y));
        var c = transform.Transform(new PointD(area.X, area.Bottom));
        var d = transform.Transform(BottomRight(area));
        return Union(RectD.FromCorners(a, d), RectD.FromCorners(b, c));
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

    private static PointD TopLeft(RectD rectangle)
    {
        return new(rectangle.X, rectangle.Y);
    }

    private static PointD BottomRight(RectD rectangle)
    {
        return new(rectangle.Right, rectangle.Bottom);
    }
}
