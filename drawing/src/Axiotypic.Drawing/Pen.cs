// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace Axiotypic.Drawing;

/// <summary>Says how to draw a line or an outline. A pen never changes, and threads can share one.</summary>
/// <remarks>
/// The stroke lies half on each side of the path. The options and their defaults follow
/// <see href="https://www.w3.org/TR/SVG2/painting.html#StrokeProperties">SVG</see>.
/// </remarks>
public sealed class Pen
{
    private readonly ImmutableArray<double> _dashes = [];

    /// <summary>Creates a pen that draws solid lines.</summary>
    /// <param name="color">The color of the stroke.</param>
    /// <param name="width">The width in logical units. A pen with no width draws nothing.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is negative or not finite.</exception>
    [JsonConstructor] // With two public constructors, System.Text.Json has to be told which one reads a pen.
    public Pen(Rgba32 color, double width)
    {
        Color = color;
        Width = Finite.Length(width);
    }

    /// <summary>Creates a copy of a pen. Set the options to change after it.</summary>
    /// <remarks>
    /// In C#, <c>new Pen(pen) { DashPhase = 3 }</c> changes only the phase. In F#, write <c>Pen(pen, DashPhase = 3.)</c>.
    /// The copy shares the immutable array of <see cref="Dashes"/>. To change the color or the width, start from
    /// <see cref="Pen(Rgba32, double)"/>.
    /// </remarks>
    /// <param name="source">The pen to copy. It does not change.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    public Pen(Pen source)
    {
        ArgumentNullException.ThrowIfNull(source);

        Color = source.Color;
        Width = source.Width;
        Join = source.Join;
        Cap = source.Cap;
        MiterLimit = source.MiterLimit;
        // The pattern cannot change, so reuse its measured length even when the copy changes the phase.
        _dashes = source._dashes;
        DashCycle = source.DashCycle;
        DashPhase = source.DashPhase;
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
    /// <para>
    /// The lengths are in logical units along the path, and the width of the pen does not change them. Matplotlib and R
    /// usually multiply them by the line width, so multiply them yourself to match. A transform that enlarges a picture
    /// lengthens its dashes too.
    /// </para>
    /// <para>
    /// Round and square caps make each dash longer by half the width at both ends, and so make the gaps shorter.
    /// </para>
    /// <para>
    /// The pattern continues around corners and starts again at each contour. If it has an odd number of lengths, dashes
    /// and gaps change places in every other repeat: <c>[5, 3, 2]</c> draws 5, skips 3, draws 2, skips 5, draws 3 and
    /// skips 2. A dash with no length draws only its caps. The pen keeps the immutable array.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">A length is negative or not finite.</exception>
    /// <exception cref="ArgumentException">The lengths add up to zero, or to more than a double can hold.</exception>
    public ImmutableArray<double> Dashes
    {
        get => _dashes;
        init
        {
            DashCycle = MeasureCycle(value);
            _dashes = value.IsDefault ? [] : value;
        }
    }

    /// <summary>Gets how far into the pattern of <see cref="Dashes"/> each contour starts.</summary>
    /// <remarks>
    /// The phase is in the same units as <see cref="Dashes"/>. With the pattern <c>[4, 2]</c> and butt caps, a phase of 1
    /// draws 3 units, skips 2 and goes on with a whole dash of 4. A phase of -1 starts 1 unit before the pattern, so it
    /// skips 1 unit and then draws 4. The phase has no effect on a solid line.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not finite.</exception>
    public double DashPhase { get; init => field = Finite.Argument(value); }

    internal bool IsVisible => Color.A > 0 && Width > 0;

    // Keep the result of validation so a renderer can reuse this pen without summing the pattern on every stroke.
    internal double DashCycle { get; private init; }

    // Use the same sums for the cycle, the phase and the stroke. A boundary one step away from a
    // vertex can add or remove a whole cap. Carry the rounding error into the next addition.
    internal static double AddDashDistance(double first, double second, ref double correction)
    {
        var sum = first + second;
        if (!double.IsFinite(sum))
        {
            return sum;
        }

        var lost = correction + Outward.LostInSum(first, second, sum);
        var result = sum + lost;
        if (double.IsFinite(result))
        {
            correction = lost - (result - sum);
        }

        return result;
    }

    private static double MeasureCycle(ImmutableArray<double> value)
    {
        if (value.IsDefaultOrEmpty)
        {
            return 0;
        }

        var total = 0.0;
        var correction = 0.0;
        foreach (var length in value)
        {
            total = AddDashDistance(total, Finite.Length(length, nameof(value)), ref correction);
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
