// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing;

/// <summary>A combination of moving, scaling, turning and slanting.</summary>
/// <remarks>
/// <para>
/// The new X is <c>x * M11 + y * M21 + OffsetX</c> and the new Y is <c>x * M12 + y * M22 + OffsetY</c>. The constructor
/// takes the numbers in the same order as SVG's <c>matrix</c>.
/// </para>
/// <para>
/// Start from <see cref="Identity"/> or a factory method. In C#, <c>default(Affine2D)</c> holds only zeros. It moves
/// every point to the origin and has no inverse.
/// </para>
/// <para>
/// <see cref="TransformPoint"/> moves a position, and <see cref="TransformVector"/> leaves out the move. The two
/// <c>Transform</c> methods do the same and choose by the type of the argument.
/// </para>
/// </remarks>
public readonly record struct Affine2D
{
    // The sine of the smallest angle between the axes after the transform. Each element is rounded, and a chain of
    // transforms adds to the error, so an angle below this is probably nothing but rounding.
    private const double SmallestSine = 1e-10;

    /// <summary>Creates a transform from its six numbers.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A number is not finite.</exception>
    public Affine2D(double m11, double m12, double m21, double m22, double offsetX, double offsetY)
    {
        M11 = Finite.Argument(m11);
        M12 = Finite.Argument(m12);
        M21 = Finite.Argument(m21);
        M22 = Finite.Argument(m22);
        OffsetX = Finite.Argument(offsetX);
        OffsetY = Finite.Argument(offsetY);
    }

    /// <summary>Gets the transform that leaves everything in place.</summary>
    public static Affine2D Identity { get; } = new(1, 0, 0, 1, 0, 0);

    /// <summary>Gets how much X adds to the new X.</summary>
    public double M11 { get; }

    /// <summary>Gets how much X adds to the new Y.</summary>
    public double M12 { get; }

    /// <summary>Gets how much Y adds to the new X.</summary>
    public double M21 { get; }

    /// <summary>Gets how much Y adds to the new Y.</summary>
    public double M22 { get; }

    /// <summary>Gets the distance to move right.</summary>
    public double OffsetX { get; }

    /// <summary>Gets the distance to move down.</summary>
    public double OffsetY { get; }

    /// <summary>Gets whether this transform leaves everything in place.</summary>
    /// <remarks>
    /// The comparison is exact. A transform followed by its inverse can miss by a rounding error and give
    /// <see langword="false"/>.
    /// </remarks>
    // A record prints its properties in order. Last, this one leaves the start of the text as it was.
    public bool IsIdentity => this == Identity;

    /// <summary>Creates a transform that moves everything by the same distance.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A distance is not finite.</exception>
    public static Affine2D CreateTranslation(double x, double y)
    {
        return new(1, 0, 0, 1, Finite.Argument(x), Finite.Argument(y));
    }

    /// <summary>Creates a transform that scales about the origin by one factor.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="factor"/> is not finite.</exception>
    public static Affine2D CreateScale(double factor)
    {
        return new(Finite.Argument(factor), 0, 0, factor, 0, 0);
    }

    /// <summary>Creates a transform that scales about the origin. A negative factor mirrors.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A factor is not finite.</exception>
    public static Affine2D CreateScale(double x, double y)
    {
        return new(Finite.Argument(x), 0, 0, Finite.Argument(y), 0, 0);
    }

    /// <summary>Creates a transform that scales about <paramref name="center"/> by one factor.</summary>
    /// <remarks>
    /// The center stays in place, apart from rounding. In C#, name the argument if you leave out its type, as in
    /// <c>CreateScale(2, center: new(50, 20))</c>. Without the name, the compiler cannot tell a center from a second
    /// factor.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="factor"/> is not finite.</exception>
    /// <exception cref="OverflowException">A product or sum overflows.</exception>
    public static Affine2D CreateScale(double factor, PointD center)
    {
        return CreateScale(factor).About(center);
    }

    /// <summary>
    /// Creates a transform that scales about <paramref name="center"/>. A negative factor mirrors.
    /// </summary>
    /// <remarks>The center stays in place, apart from rounding.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">A factor is not finite.</exception>
    /// <exception cref="OverflowException">A product or sum overflows.</exception>
    public static Affine2D CreateScale(double x, double y, PointD center)
    {
        return CreateScale(x, y).About(center);
    }

    /// <summary>
    /// Creates a turn about the origin. A positive angle turns clockwise on the page, so 90 sends a vector that points
    /// right to one that points down.
    /// </summary>
    /// <remarks>Whole quarter turns are exact.</remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="degrees"/> is not finite.</exception>
    public static Affine2D CreateRotationDegrees(double degrees)
    {
        // The remainder is exact. Dividing a very large angle first would round away part of a turn.
        var (sin, cos) = double.SinCosPi(Finite.Argument(degrees) % 360 / 180);
        return new(cos, sin, -sin, cos, 0, 0);
    }

    /// <summary>
    /// Creates a turn about <paramref name="center"/>. A positive angle turns clockwise on the page.
    /// </summary>
    /// <remarks>The center stays in place, apart from rounding.</remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="degrees"/> is not finite.</exception>
    /// <exception cref="OverflowException">A product or sum overflows.</exception>
    public static Affine2D CreateRotationDegrees(double degrees, PointD center)
    {
        return CreateRotationDegrees(degrees).About(center);
    }

    /// <summary>Creates a transform that applies this one first and then <paramref name="next"/>.</summary>
    /// <remarks>To place a child in its parent, use <c>child.Then(parent)</c>.</remarks>
    /// <exception cref="OverflowException">A product or sum overflows.</exception>
    public Affine2D Then(Affine2D next)
    {
        return new(
            Finite.Result((M11 * next.M11) + (M12 * next.M21)),
            Finite.Result((M11 * next.M12) + (M12 * next.M22)),
            Finite.Result((M21 * next.M11) + (M22 * next.M21)),
            Finite.Result((M21 * next.M12) + (M22 * next.M22)),
            Finite.Result((OffsetX * next.M11) + (OffsetY * next.M21) + next.OffsetX),
            Finite.Result((OffsetX * next.M12) + (OffsetY * next.M22) + next.OffsetY));
    }

    /// <summary>Transforms a position.</summary>
    /// <remarks>
    /// In C#, the compiler cannot choose an overload for <c>Transform(new(1, 2))</c>. Call <see cref="TransformPoint"/>,
    /// or name the type or the argument, as in <c>Transform(point: new(1, 2))</c>.
    /// </remarks>
    /// <exception cref="OverflowException">A product or sum overflows.</exception>
    public PointD Transform(PointD point)
    {
        return new(
            Finite.Result((point.X * M11) + (point.Y * M21) + OffsetX),
            Finite.Result((point.X * M12) + (point.Y * M22) + OffsetY));
    }

    /// <summary>Transforms a displacement. Moving everything does not change it.</summary>
    /// <remarks>
    /// In C#, the compiler cannot choose an overload for <c>Transform(new(1, 2))</c>. Call <see cref="TransformVector"/>,
    /// or name the type or the argument, as in <c>Transform(vector: new(1, 2))</c>.
    /// </remarks>
    /// <exception cref="OverflowException">A product or sum overflows.</exception>
    public VectorD Transform(VectorD vector)
    {
        return new(
            Finite.Result((vector.X * M11) + (vector.Y * M21)),
            Finite.Result((vector.X * M12) + (vector.Y * M22)));
    }

    /// <summary>Transforms a position.</summary>
    /// <exception cref="OverflowException">A product or sum overflows.</exception>
    public PointD TransformPoint(PointD point)
    {
        return Transform(point);
    }

    /// <summary>Transforms a displacement. Moving everything does not change it.</summary>
    /// <exception cref="OverflowException">A product or sum overflows.</exception>
    public VectorD TransformVector(VectorD vector)
    {
        return Transform(vector);
    }

    /// <summary>Finds the transform that undoes this one.</summary>
    /// <remarks>
    /// This sees only the six numbers. In a chain of transforms with very different scales, rounding can make a flat one
    /// look like a thin one that has an inverse.
    /// </remarks>
    /// <returns>
    /// <see langword="false"/> if this transform flattens the plane to a line or a point, comes so close that rounding
    /// decides the answer, or has numbers too large or small to invert. <paramref name="inverse"/> is then all zeros.
    /// </returns>
    public bool TryInvert(out Affine2D inverse)
    {
        // The caller can use the same variable for this transform and its inverse.
        var determinant = (M11 * M22) - (M12 * M21);

        // The X axis lands on (M11, M12) and the Y axis on (M21, M22). The determinant is the product of their lengths
        // and the sine of the angle between them. Comparing with the lengths, and not with the largest element, keeps
        // transforms that only scale one axis far more than the other. A subnormal determinant can lose too many
        // digits to give a useful inverse.
        var lengths = double.Hypot(M11, M12) * double.Hypot(M21, M22);
        if (!double.IsNormal(determinant) || !(Math.Abs(determinant) > SmallestSine * lengths))
        {
            inverse = default;
            return false;
        }

        var m11 = M22 / determinant;
        var m12 = -M12 / determinant;
        var m21 = -M21 / determinant;
        var m22 = M11 / determinant;
        var offsetX = -((OffsetX * m11) + (OffsetY * m21));
        var offsetY = -((OffsetX * m12) + (OffsetY * m22));
        if (!double.IsFinite(m11) || !double.IsFinite(m12) || !double.IsFinite(m21) || !double.IsFinite(m22)
            || !double.IsFinite(offsetX) || !double.IsFinite(offsetY))
        {
            inverse = default;
            return false;
        }

        inverse = new(m11, m12, m21, m22, offsetX, offsetY);
        return true;
    }

    // Moves the center to the origin, applies this transform and moves the center back. Only for a transform with no
    // offset. Near the identity, subtracting the transformed center from the center would round away a small offset when
    // the center is far from the origin. One minus the element is exact there.
    private Affine2D About(PointD center)
    {
        return new(
            M11,
            M12,
            M21,
            M22,
            Finite.Result((center.X * (1 - M11)) - (center.Y * M21)),
            Finite.Result((center.Y * (1 - M22)) - (center.X * M12)));
    }
}
