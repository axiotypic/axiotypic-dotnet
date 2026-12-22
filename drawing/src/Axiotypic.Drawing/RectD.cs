// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing;

/// <summary>A rectangle with level sides, given by its top-left corner and its size.</summary>
public readonly record struct RectD
{
    /// <summary>Creates a rectangle from its top-left corner and its size.</summary>
    /// <remarks>Use <see cref="FromCorners"/> for two corners that can be in any order.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A number is not finite, a length is negative, or the right or bottom edge is too large for a coordinate.
    /// </exception>
    public RectD(double x, double y, double width, double height)
    {
        X = Finite.Argument(x);
        Y = Finite.Argument(y);
        Width = Finite.Length(width);
        Height = Finite.Length(height);
        _ = Finite.Argument(Right, nameof(width));
        _ = Finite.Argument(Bottom, nameof(height));
    }

    /// <summary>Gets the left edge.</summary>
    public double X { get; }

    /// <summary>Gets the top edge.</summary>
    public double Y { get; }

    /// <summary>Gets the width.</summary>
    public double Width { get; }

    /// <summary>Gets the height.</summary>
    public double Height { get; }

    /// <summary>Gets the right edge.</summary>
    public double Right => X + Width;

    /// <summary>Gets the bottom edge.</summary>
    public double Bottom => Y + Height;

    /// <summary>Creates the rectangle that spans two opposite corners, given in any order.</summary>
    /// <remarks>The rectangle always covers both corners. Rounding can make it larger by one step of a double.</remarks>
    /// <exception cref="OverflowException">The corners are too far apart.</exception>
    public static RectD FromCorners(PointD first, PointD second)
    {
        var (x, width) = Span(first.X, second.X);
        var (y, height) = Span(first.Y, second.Y);
        return new(x, y, width, height);
    }

    private static (double Start, double Length) Span(double first, double second)
    {
        var (start, end) = first <= second ? (first, second) : (second, first);
        var length = end - start;

        // Rounding can leave start + length short of the end, as it does from -7.1 to 0.3.
        if (start + length < end)
        {
            length = Math.BitIncrement(length);
        }

        // An infinite length makes the far edge infinite too, so this checks both.
        _ = Finite.Result(start + length);
        return (start, length);
    }
}
