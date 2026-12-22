// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Drawing;

/// <summary>Decides how many decimals a number in an SVG file needs, and writes it.</summary>
/// <remarks>
/// A viewer adds up the errors of a symbol, its position and every transform around them. Three decimals move a point
/// by at most 0.00071 units, so a symbol and its position come to 0.00142. Joining points that nearly touch can add
/// 0.0001. All the transforms share the other 0.00048 of the 0.002 units that the writer promises.
/// </remarks>
internal static class SvgNumber
{
    /// <summary>The most characters that one number can take: a sign, 309 digits, a point and the decimals.</summary>
    internal const int MaximumLength = 1 + 309 + 1 + FactorDigits + MaximumExtra;

    private const int PositionDigits = 3;
    private const int FactorDigits = 9;

    // One transform moves a point by at most 0.000022 units, so this many come to 0.00044.
    private const double SharedDepth = 20;

    // The largest double has 309 digits before the point, so no scale needs more decimals than that.
    private const int MaximumExtra = 309;

    /// <summary>Finds the decimals for positions and lengths that are drawn enlarged by a scale.</summary>
    internal static int PositionDecimals(double scale)
    {
        return PositionDigits + Extra(scale);
    }

    /// <summary>Finds how close two points of a stroke must be for the file to join them.</summary>
    internal static double Nearby(double scale)
    {
        return 0.0001 / Math.Max(scale, 1);
    }

    /// <summary>Finds the decimals for numbers whose errors add up, such as the lengths of repeated dashes.</summary>
    internal static int FactorDecimals(double scale)
    {
        return FactorDigits + Extra(scale);
    }

    /// <summary>Finds the decimals for the six numbers of a transform.</summary>
    /// <param name="scale">How much the picture around the transform is enlarged.</param>
    /// <param name="ink">What the transform applies to. An error in a factor moves a distant point further.</param>
    /// <param name="origin">The point that the file measures that ink from.</param>
    /// <param name="depth">The most transforms that apply to any one point in the file. Their errors add up.</param>
    internal static int TransformDecimals(double scale, RectD ink, PointD origin, int depth)
    {
        // Nine decimals move a point 10,000 units away by at most 0.000015 units. A point 1 unit away in a picture that
        // is enlarged 10,000 times moves furthest, by 0.000022.
        var reach = Math.Max(
            Math.Max(Math.Abs(ink.X - origin.X), Math.Abs(ink.Right - origin.X)),
            Math.Max(Math.Abs(ink.Y - origin.Y), Math.Abs(ink.Bottom - origin.Y)));
        return FactorDigits + Extra(scale * Math.Max(reach, 1) / 10_000 * Math.Max(depth / SharedDepth, 1));
    }

    /// <summary>Finds the most that a transform lengthens any distance.</summary>
    internal static double Stretch(Affine2D transform)
    {
        // Any 2 by 2 matrix is the sum of a scaled turn and a scaled mirror image. In some direction, the two add up.
        // Halving first keeps the sums finite.
        var (a, b, c, d) = (transform.M11 / 2, transform.M12 / 2, transform.M21 / 2, transform.M22 / 2);
        return double.Hypot(a + d, b - c) + double.Hypot(a - d, b + c);
    }

    /// <summary>Writes a number with no zeros at the end and no minus sign on zero.</summary>
    /// <returns>The number of characters.</returns>
    internal static int Format(double value, int decimals, Span<char> destination)
    {
        Span<char> format = stackalloc char[4];
        format[0] = 'F';
        _ = decimals.TryFormat(format[1..], out var digits, provider: CultureInfo.InvariantCulture);
        _ = value.TryFormat(destination, out var length, format[..(digits + 1)], CultureInfo.InvariantCulture);

        // There is always a point, so this cannot remove a zero from a whole number.
        var text = destination[..length].TrimEnd('0').TrimEnd('.');
        if (text is "-0")
        {
            destination[0] = '0';
            return 1;
        }

        return text.Length;
    }

    internal static string Format(double value, int decimals)
    {
        Span<char> text = stackalloc char[MaximumLength];
        return new(text[..Format(value, decimals, text)]);
    }

    /// <summary>Writes a miter limit, rounded up so that a corner that just meets it keeps its point.</summary>
    internal static string FormatLimit(double value)
    {
        // Some viewers leave out a whole line that has a very large limit. This one cuts only corners sharper than
        // 0.012 degrees, whose points would be 10,000 times as long as the pen is wide.
        var limit = Math.Min(value, 10_000);
        var rounded = Math.Round(limit, FactorDigits);
        return Format(rounded < limit ? rounded + 1e-9 : rounded, FactorDigits);
    }

    /// <summary>Finds how many decimals keep an error the same size on the page after enlarging it.</summary>
    private static int Extra(double scale)
    {
        // A turn has a scale of 1, give or take its last digit. The margin stops that digit from deciding.
        var digits = 0;
        for (var limit = 1 + 1e-9; limit < scale; limit *= 10)
        {
            digits++;
        }

        return digits;
    }
}
