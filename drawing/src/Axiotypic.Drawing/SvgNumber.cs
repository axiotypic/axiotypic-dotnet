// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Drawing;

/// <summary>Decides how many decimals a number in an SVG file needs, and writes it.</summary>
/// <remarks>
/// A viewer adds up the errors of a symbol, its position and every transform around them. Three decimals move a point
/// by at most 0.00071 units, so a symbol and its position come to 0.00142. Joining points that nearly touch can add
/// 0.0001. All the transforms share the other 0.00048 of the target of 0.002 units.
/// </remarks>
internal static class SvgNumber
{
    /// <summary>Room for a sign, 309 digits, a point and the decimals of a transform.</summary>
    /// <remarks>A tiny length can need 326 decimals, but has just one digit before the point.</remarks>
    internal const int MaximumLength = 1 + 309 + 1 + FactorDigits + MaximumExtra;

    private const int PositionDigits = 3;
    private const int FactorDigits = 9;

    // One transform moves a point by at most 0.000022 units, so this many come to 0.00044.
    private const double SharedDepth = 20;

    // If the product of nested scales overflows, even the smallest double can be visible. Its first nonzero
    // digit is at decimal place 324. Keep 17 significant digits there so it can round-trip.
    private const int MaximumExtra = 340 - PositionDigits;

    // Below this, doubles are at most one apart, so a product keeps its whole part.
    private const double WholeLimit = 1L << 53;

    // A double holds each of these exactly.
    private static ReadOnlySpan<double> PowersOfTen =>
        [1, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11, 1e12];

    /// <summary>Finds the decimals for positions and lengths that are drawn enlarged by a scale.</summary>
    internal static int PositionDecimals(double scale)
    {
        return PositionDigits + Extra(scale);
    }

    /// <summary>Keeps three significant digits in a length too small for the usual three decimal places.</summary>
    /// <remarks>A zero can hide the whole page or a stroke, or turn a dashed line solid.</remarks>
    internal static int LengthDecimals(double length, int decimals)
    {
        var size = Math.Abs(length);
        return size is > 0 and < 0.001 ? Math.Max(decimals, 2 - (int)Math.Floor(Math.Log10(size))) : decimals;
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
    /// <param name="transform">The transform from a nested picture to its parent.</param>
    /// <param name="scale">How much the picture around the transform is enlarged.</param>
    /// <param name="ink">What the transform applies to. An error in a factor moves a distant point further.</param>
    /// <param name="origin">The point that the file measures that ink from.</param>
    /// <param name="depth">The most transforms that apply to any one point in the file. Their errors add up.</param>
    internal static int TransformDecimals(Affine2D transform, double scale, RectD ink, PointD origin, int depth)
    {
        // Nine decimals move a point 10,000 units away by at most 0.000015 units. A point 1 unit away in a picture that
        // is enlarged 10,000 times moves furthest, by 0.000022.
        var reach = Math.Max(
            Math.Max(Math.Abs(ink.X - origin.X), Math.Abs(ink.Right - origin.X)),
            Math.Max(Math.Abs(ink.Y - origin.Y), Math.Abs(ink.Bottom - origin.Y)));
        var decimals = FactorDigits + Extra(scale * Math.Max(reach, 1) / 10_000 * Math.Max(depth / SharedDepth, 1));

        // A small change to the numbers can flatten a picture or reflect it. If each changes by at most u/2,
        // the determinant changes by at most 2 * largest * u + u²/2. Keep u below about |det| / (10 * largest)
        // so the determinant keeps its sign. The builder accepts only transforms with a finite inverse.
        var (a, b, c, d) = (transform.M11, transform.M12, transform.M21, transform.M22);
        var largest = Math.Max(Math.Max(Math.Abs(a), Math.Abs(b)), Math.Max(Math.Abs(c), Math.Abs(d)));
        var determinant = (a * d) - (b * c);
        return Math.Max(decimals, 1 + Extra(largest / Math.Abs(determinant)));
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
        if (TryFormatWhole(value, decimals, destination, out var written))
        {
            return written;
        }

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

    /// <summary>
    /// Writes the same characters as <see cref="Format(double, int, Span{char})"/>, but faster, by counting in units of the
    /// last decimal. It returns false for a number that is too large or has too many decimals.
    /// </summary>
    internal static bool TryFormatWhole(double value, int decimals, Span<char> destination, out int length)
    {
        length = 0;
        if (decimals >= PowersOfTen.Length)
        {
            return false;
        }

        var power = PowersOfTen[decimals];
        var magnitude = Math.Abs(value);
        var product = magnitude * power;

        // NaN fails this too.
        if (!(product < WholeLimit))
        {
            return false;
        }

        // The product and what its rounding took away add up to the exact value. The distance from the middle of two whole
        // numbers is exact wherever it is small enough to matter. The F format rounds a tie to the even number, so this does.
        var lost = Math.FusedMultiplyAdd(magnitude, power, -product);
        var count = (long)product;
        var aboveMiddle = product - count - 0.5;
        if (aboveMiddle > -lost || (aboveMiddle == -lost && long.IsOddInteger(count)))
        {
            count++;
        }

        if (value < 0 && count != 0)
        {
            destination[length++] = '-';
        }

        var (whole, fraction) = long.DivRem(count, (long)power);
        _ = whole.TryFormat(destination[length..], out var digits, provider: CultureInfo.InvariantCulture);
        length += digits;
        if (fraction != 0)
        {
            destination[length] = '.';
            for (var place = length + decimals; place > length; place--)
            {
                (fraction, var digit) = long.DivRem(fraction, 10);
                destination[place] = (char)('0' + digit);
            }

            length = destination[..(length + decimals + 1)].TrimEnd('0').Length;
        }

        return true;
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
        if (double.IsPositiveInfinity(scale))
        {
            return MaximumExtra;
        }

        // A turn has a scale of 1, give or take its last digit. The margin stops that digit from deciding.
        var digits = 0;
        for (var limit = 1 + 1e-9; limit < scale; limit *= 10)
        {
            digits++;
        }

        return digits;
    }
}
