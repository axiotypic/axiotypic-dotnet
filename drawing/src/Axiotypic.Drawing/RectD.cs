// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;

namespace Axiotypic.Drawing;

/// <summary>A rectangle with level sides, given by its top-left corner and its size.</summary>
/// <remarks>
/// Two rectangles overlap if they share some area. Rectangles that only touch do not, and neither does one with no width or
/// no height. All comparisons use the four edges as they are and allow no tolerance for rounding.
/// </remarks>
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
        Finite.Edge(Right, width);
        Finite.Edge(Bottom, height);
    }

    /// <summary>Creates a rectangle from its top-left corner and its size.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The right or bottom edge is too large for a coordinate.</exception>
    public RectD(PointD location, SizeD size)
    {
        X = location.X;
        Y = location.Y;
        Width = size.Width;
        Height = size.Height;
        Finite.Edge(Right, size);
        Finite.Edge(Bottom, size);
    }

    /// <summary>Gets the left edge. This is the same as <see cref="Left"/>.</summary>
    public double X { get; }

    /// <summary>Gets the top edge. This is the same as <see cref="Top"/>.</summary>
    public double Y { get; }

    /// <summary>Gets the width.</summary>
    public double Width { get; }

    /// <summary>Gets the height.</summary>
    public double Height { get; }

    /// <summary>Gets the left edge. This is the same as <see cref="X"/>.</summary>
    public double Left => X;

    /// <summary>Gets the top edge. This is the same as <see cref="Y"/>.</summary>
    public double Top => Y;

    /// <summary>Gets the right edge.</summary>
    public double Right => X + Width;

    /// <summary>Gets the bottom edge.</summary>
    public double Bottom => Y + Height;

    /// <summary>Gets the top-left corner.</summary>
    public PointD Location => new(X, Y);

    /// <summary>Gets the width and the height.</summary>
    public SizeD Size => new(Width, Height);

    /// <summary>Gets the point halfway between opposite edges.</summary>
    // Adding the two edges first could overflow.
    public PointD Center => new(X + (Width / 2), Y + (Height / 2));

    /// <summary>Creates the rectangle that spans two opposite corners, given in any order.</summary>
    /// <remarks>The rectangle always covers both corners. Rounding can make it larger by one step of a double.</remarks>
    /// <exception cref="OverflowException">The corners are too far apart.</exception>
    public static RectD FromCorners(PointD first, PointD second)
    {
        var (x, width) = Span(first.X, second.X);
        var (y, height) = Span(first.Y, second.Y);
        return new(x, y, width, height);
    }

    /// <summary>Finds the area that two rectangles share, or no value if they do not overlap.</summary>
    /// <remarks>
    /// The result always has a width and a height. If one rectangle contains the other, the result is the inner one.
    /// Otherwise it covers the whole overlap, and rounding can make it larger by one step of a double.
    /// </remarks>
    public static RectD? Intersect(RectD first, RectD second)
    {
        return !first.IntersectsWith(second) ? null
            : first.Contains(second) ? second
            : second.Contains(first) ? first
            : FromCorners(
                new(Math.Max(first.X, second.X), Math.Max(first.Y, second.Y)),
                new(Math.Min(first.Right, second.Right), Math.Min(first.Bottom, second.Bottom)));
    }

    /// <summary>Finds the smallest rectangle that contains two others.</summary>
    /// <remarks>
    /// A rectangle with no width or no height still counts, even <c>default(RectD)</c>, which is a point at the origin. If one
    /// rectangle contains the other, the result is the outer one. Otherwise, rounding can make the result larger by one step of
    /// a double.
    /// </remarks>
    /// <exception cref="OverflowException">The rectangles are too far apart.</exception>
    public static RectD Union(RectD first, RectD second)
    {
        return first.Contains(second) ? first
            : second.Contains(first) ? second
            : FromCorners(
                new(Math.Min(first.X, second.X), Math.Min(first.Y, second.Y)),
                new(Math.Max(first.Right, second.Right), Math.Max(first.Bottom, second.Bottom)));
    }

    /// <summary>Says whether a point is in this rectangle. The left and top edges are in it. The right and bottom are not.</summary>
    /// <remarks>
    /// A point on the line between two cells of a grid is therefore in one cell only. A rectangle with no width or no height
    /// contains no point.
    /// </remarks>
    public bool Contains(PointD point)
    {
        return point.X >= X && point.X < Right && point.Y >= Y && point.Y < Bottom;
    }

    /// <summary>Says whether another rectangle is inside this one. Their edges can touch.</summary>
    /// <remarks>A rectangle contains itself, and it can contain one with no width or no height.</remarks>
    public bool Contains(RectD other)
    {
        return other.X >= X && other.Right <= Right && other.Y >= Y && other.Bottom <= Bottom;
    }

    /// <summary>Says whether two rectangles share some area. Rectangles that only touch do not.</summary>
    /// <remarks>A rectangle with no width or no height shares no area with any other, even inside it.</remarks>
    public bool IntersectsWith(RectD other)
    {
        return Math.Max(X, other.X) < Math.Min(Right, other.Right) && Math.Max(Y, other.Y) < Math.Min(Bottom, other.Bottom);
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

    // The generated text would repeat the same numbers as Left, Top, Location, Size and Center.
    private bool PrintMembers(StringBuilder builder)
    {
        _ = builder.Append(
            CultureInfo.CurrentCulture,
            $"X = {X}, Y = {Y}, Width = {Width}, Height = {Height}, Right = {Right}, Bottom = {Bottom}");
        return true;
    }
}
