// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing;

/// <summary>Moves the numbers of a picture that is recorded far from its own origin, such as dates or map grids.</summary>
/// <remarks>
/// Browsers hold a point in single precision, which has about seven digits. A point 1,790,000,000 units from the origin
/// of its picture then moves by up to 64 units, even where the transform brings it back to the page. The writer
/// measures such a picture from a point near the page instead, and corrects the transform in double precision.
/// </remarks>
internal static class SvgOrigin
{
    // At this distance, single precision moves a point by up to 0.0005 units.
    private const double Far = 10_000;

    /// <summary>Finds the point of a nested picture that shows nearest to a point of its parent.</summary>
    internal static PointD FindFocus(PictureCommand.Nested nested, PointD parentFocus)
    {
        _ = nested.Transform.TryInvert(out var inverse);
        var (x, y) = (parentFocus.X, parentFocus.Y);
        var ink = nested.Picture.InkBounds!.Value;
        return new(
            Limit((x * inverse.M11) + (y * inverse.M21) + inverse.OffsetX, ink.X, ink.Right),
            Limit((x * inverse.M12) + (y * inverse.M22) + inverse.OffsetY, ink.Y, ink.Bottom));
    }

    /// <summary>Chooses where to measure one axis from. It is the picture's own origin unless that is far away.</summary>
    /// <param name="focus">The place on the axis that shows on the page.</param>
    /// <param name="scale">How much the axis is enlarged on the page.</param>
    internal static double Choose(double focus, double scale)
    {
        if (!(Math.Abs(focus) * scale > Far))
        {
            return 0;
        }

        // A round number keeps whole numbers whole. A power of two keeps the subtraction exact. This one is at most
        // 1500 units long on the page. That is no power of two itself, so the last digit of a scale of 1 cannot decide.
        // Nested scales can multiply to infinity, which would leave no such number.
        return focus - Math.IEEERemainder(focus, Math.ScaleB(1, Math.ILogB(1500 / Math.Min(scale, 1e300))));
    }

    /// <summary>Changes a transform to suit new origins, so that every mark stays in its place.</summary>
    /// <param name="transform">The transform from a nested picture to its parent.</param>
    /// <param name="from">The new origin of the nested picture.</param>
    /// <param name="to">The new origin of the parent.</param>
    internal static Affine2D Move(Affine2D transform, PointD from, PointD to)
    {
        var offset = transform.Transform(from) - to;
        return new(transform.M11, transform.M12, transform.M21, transform.M22, offset.X, offset.Y);
    }

    // NaN gives the low end.
    private static double Limit(double value, double low, double high)
    {
        return value >= low ? Math.Min(value, high) : low;
    }
}
