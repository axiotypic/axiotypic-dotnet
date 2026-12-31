// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>Where the text of a category comes from.</summary>
internal enum CategoryTextSource
{
    /// <summary>The value alone. Equal values have the same text.</summary>
    Inferred,

    /// <summary>A category that the source declares, written in full.</summary>
    Declared,

    /// <summary>A value label of the caller.</summary>
    Label,
}

/// <summary>The text that an axis shows for a category.</summary>
internal readonly record struct CategoryText(string Text, CategoryTextSource Source)
{
    /// <summary>Finds the text on which two layers agree, or returns null if they differ.</summary>
    /// <remarks>
    /// Call this for equal keys only. A declared category can be written as 1.0, and a layer without categories has 1 for the same
    /// number. The declared text then counts. A label is the caller's own, so it must be the same in both.
    /// </remarks>
    public static CategoryText? Join(CategoryText first, CategoryText second)
    {
        return (first.Source, second.Source) switch
        {
            (CategoryTextSource.Declared, CategoryTextSource.Inferred) => first,
            (CategoryTextSource.Inferred, CategoryTextSource.Declared) => second,
            _ when first.Text != second.Text => null,
            _ => first.Source >= second.Source ? first : second,
        };
    }

    /// <summary>Writes a value so that equal numbers have equal text, whatever digits or sign of zero they keep.</summary>
    /// <remarks>
    /// Columns compare their values with <c>Equals</c>. The decimals 1.0 and 1.00 are equal, and so are 0.0 and -0.0. Two equal
    /// figures would otherwise show different categories.
    /// </remarks>
    public static string Infer(object value)
    {
        var text = Write(value);
        return value switch
        {
            decimal or Decimal32 or Decimal64 or Decimal128
                or NaFloat<Decimal32> or NaFloat<Decimal64> or NaFloat<Decimal128> => Shorten(text),
            double or float or Half or BFloat16 or NFloat or NaFloat<double> or NaFloat<float> or NaFloat<Half> or NaFloat<BFloat16>
                or NaFloat<NFloat> => text == "-0" ? "0" : text,

            // Adding zero turns a negative zero into a positive one and changes no other number.
            Complex number => Write(new Complex(number.Real + 0.0, number.Imaginary + 0.0)),
            _ => text,
        };
    }

    /// <summary>Writes a value in full, with every digit that it keeps.</summary>
    public static string Write(object value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";

    // Leaves out zeros after the last digit. A decimal floating-point number can also have several exponents, such as 1000 and 1E+03.
    private static string Shorten(string text)
    {
        var exponentAt = text.IndexOf('E', StringComparison.Ordinal);
        var mantissa = (exponentAt < 0 ? text : text[..exponentAt]).TrimStart('-');
        var point = mantissa.IndexOf('.', StringComparison.Ordinal);
        var allDigits = mantissa.Replace(".", "", StringComparison.Ordinal);
        if (allDigits.Length == 0 || allDigits.Any(digit => !char.IsAsciiDigit(digit)))
        {
            // Not a finite number.
            return text;
        }

        var digits = allDigits.TrimStart('0');
        if (digits.Length == 0)
        {
            return "0";
        }

        // The number is 0.digits times ten to this power.
        var power = (point < 0 ? mantissa.Length : point) - (allDigits.Length - digits.Length)
            + (exponentAt < 0 ? 0 : int.Parse(text.AsSpan(exponentAt + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture));
        digits = digits.TrimEnd('0');
        var sign = text[0] == '-' ? "-" : "";

        // The type with the most digits has 34, and the smallest decimal starts 28 places after the point.
        return power switch
        {
            > 34 or < -28 => string.Create(
                CultureInfo.InvariantCulture, $"{sign}{digits[0]}{(digits.Length > 1 ? "." : "")}{digits.AsSpan(1)}E{power - 1:+00;-00}"),
            <= 0 => $"{sign}0.{new string('0', -power)}{digits}",
            _ when digits.Length <= power => $"{sign}{digits.PadRight(power, '0')}",
            _ => $"{sign}{digits.AsSpan(0, power)}.{digits.AsSpan(power)}",
        };
    }
}
