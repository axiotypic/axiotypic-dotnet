// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
using Axiotypic.Text.Json;

namespace Axiotypic.DataFrames.Import;

// Validate the grammar before the shared digit check. No culture-dependent input goes to a JSON parser.
internal static class TextDecimal
{
    internal static decimal Parse(ReadOnlySpan<char> text, CultureInfo culture)
    {
        var format = culture.NumberFormat;
        ReadOnlySpan<char> input = text;
        Span<byte> digits = text.Length <= 128 ? stackalloc byte[128] : new byte[text.Length];
        int written = 0;
        Sign(ref input, format, digits, ref written);
        Digits(ref input, digits, ref written);
        if (input.StartsWith(format.NumberDecimalSeparator, StringComparison.Ordinal))
        {
            input = input[format.NumberDecimalSeparator.Length..];
            digits[written++] = (byte)'.';
            Digits(ref input, digits, ref written);
        }

        if (!input.IsEmpty && input[0] is 'e' or 'E')
        {
            input = input[1..];
            digits[written++] = (byte)'e';
            Sign(ref input, format, digits, ref written);
            Digits(ref input, digits, ref written);
        }

        if (!input.IsEmpty)
        {
            throw new FormatException();
        }

        try
        {
            return Utf8JsonNumberReader.ReadExactDigits<decimal>(digits[..written]);
        }
        catch (JsonException)
        {
            throw new OverflowException("The value cannot be represented exactly as a decimal.");
        }
    }

    private static void Sign(ref ReadOnlySpan<char> input, NumberFormatInfo format, scoped Span<byte> digits, ref int written)
    {
        if (format.NegativeSign.Length > 0 && input.StartsWith(format.NegativeSign, StringComparison.Ordinal))
        {
            digits[written++] = (byte)'-';
            input = input[format.NegativeSign.Length..];
        }
        else if (format.PositiveSign.Length > 0 && input.StartsWith(format.PositiveSign, StringComparison.Ordinal))
        {
            input = input[format.PositiveSign.Length..];
        }
        else if (input.StartsWith('-') && IsDash(format.NegativeSign))
        {
            digits[written++] = (byte)'-';
            input = input[1..];
        }
    }

    // Many cultures use U+2212, but programs often write a hyphen. The runtime parsers accept a hyphen for these signs,
    // so a decimal column must too. They do not accept it if the sign has a direction mark, as in Arabic and Hebrew.
    private static bool IsDash(string sign) =>
        sign is ['\u2012' or '\u207B' or '\u208B' or '\u2212' or '\u2796' or '\uFE63' or '\uFF0D'];

    private static void Digits(ref ReadOnlySpan<char> input, scoped Span<byte> digits, ref int written)
    {
        int count = 0;
        while (count < input.Length && char.IsAsciiDigit(input[count]))
        {
            digits[written++] = (byte)input[count++];
        }

        if (count == 0)
        {
            throw new FormatException();
        }

        input = input[count..];
    }
}
