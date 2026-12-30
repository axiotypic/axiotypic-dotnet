// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Drawing;

/// <summary>Says how to draw a line or an outline. A pen never changes, and threads can share one.</summary>
/// <remarks>
/// The stroke lies half on each side of the path. The options and their defaults follow
/// <see href="https://www.w3.org/TR/SVG2/painting.html#StrokeProperties">SVG</see>.
/// </remarks>
public sealed class Pen
{
    /// <summary>Creates a pen that draws solid lines.</summary>
    /// <param name="color">The color of the stroke.</param>
    /// <param name="width">The width in logical units. A pen with no width draws nothing.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is negative or not finite.</exception>
    public Pen(Rgba32 color, double width)
    {
        Color = color;
        Width = Finite.Length(width);
    }

    /// <summary>Gets the color.</summary>
    public Rgba32 Color { get; }

    /// <summary>Gets the width in logical units. A transform that enlarges a picture widens its strokes too.</summary>
    public double Width { get; }

    /// <summary>Gets the shape of a corner.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a known join.</exception>
    public LineJoin Join
    {
        get;
        init => field = value is LineJoin.Miter or LineJoin.Round or LineJoin.Bevel
            ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, "Use a known join.");
    }

    /// <summary>Gets the shape of an end.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a known cap.</exception>
    public LineCap Cap
    {
        get;
        init => field = value is LineCap.Butt or LineCap.Round or LineCap.Square
            ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, "Use a known cap.");
    }

    /// <summary>
    /// Gets how long the point of a <see cref="LineJoin.Miter"/> join can be, as a multiple of <see cref="Width"/>.
    /// </summary>
    /// <remarks>
    /// The length runs from the inner corner of the stroke to the outer one. A right angle needs 1.42, and the default
    /// of 4 keeps the point at every angle above 29 degrees.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1 or not finite.</exception>
    public double MiterLimit
    {
        get;
        init => field = Finite.Argument(value) >= 1
            ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, "Use a limit of 1 or more.");
    } = 4;

    /// <summary>
    /// Gets the lengths of the dashes and gaps in turn, starting with a dash. An empty pattern draws a solid line.
    /// </summary>
    /// <remarks>
    /// The pen keeps the immutable array. The pattern starts again at each contour. If it has an odd number of
    /// lengths, dashes and gaps change places in every other repeat. A dash with no length draws only its caps.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">A length is negative or not finite.</exception>
    /// <exception cref="ArgumentException">The lengths add up to zero, or to more than a double can hold.</exception>
    public ImmutableArray<double> Dashes
    {
        get;
        init
        {
            DashCycle = MeasureCycle(value);
            field = value.IsDefault ? [] : value;
        }
    } = [];

    /// <summary>Gets how far into the pattern of <see cref="Dashes"/> each contour starts.</summary>
    /// <remarks>A negative phase starts in the repeat before the first one.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not finite.</exception>
    public double DashPhase { get; init => field = Finite.Argument(value); }

    internal bool IsVisible => Color.A > 0 && Width > 0;

    // Keep the result of validation so a renderer can reuse this pen without summing the pattern on every stroke.
    internal double DashCycle { get; private init; }

    private static double MeasureCycle(ImmutableArray<double> value)
    {
        if (value.IsDefaultOrEmpty)
        {
            return 0;
        }

        var total = 0.0;
        foreach (var length in value)
        {
            total += Finite.Length(length, nameof(value));
        }

        // A renderer that steps through a pattern with no length would never reach the end of the path.
        if (!double.IsFinite(total) || total == 0)
        {
            throw new ArgumentException("Use dash lengths with a finite total above zero.", nameof(value));
        }

        // An odd pattern takes two passes to repeat. A renderer that needs a finite cycle checks it before use.
        return value.Length % 2 == 0 ? total : 2 * total;
    }
}
