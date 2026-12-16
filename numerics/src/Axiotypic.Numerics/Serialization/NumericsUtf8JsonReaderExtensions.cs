// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// Reads schema names and numeric values for the JSON converters.
/// </summary>
internal static class NumericsUtf8JsonReaderExtensions
{
    // Even the longest span of digits cannot offset a larger exponent into UInt128 range.
    private const long ExponentLimit = (long)int.MaxValue + 40;

    // Schema names are short ASCII tokens. Bound both the allocation and the text in diagnostics.
    // A single ASCII character can take six bytes when escaped as a JSON Unicode sequence.
    public static string GetSchemaName(this ref Utf8JsonReader reader)
    {
        const int MaxLength = 64;
        var bytes = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
        if (bytes <= MaxLength * 6 && reader.GetString() is { Length: <= MaxLength } name
            && !name.AsSpan().ContainsAnyExceptInRange(' ', '~'))
        {
            return name;
        }

        throw new JsonException("Expected a short, printable ASCII property name or data type.");
    }

    /// <summary>
    /// Attempts to read the current JSON number token as a value of type <typeparamref name="T"/>.
    /// A whole-number type takes the number exactly or not at all. A floating-point type takes the
    /// nearest value it can hold, which must be finite.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> if the current token is a number; otherwise, <see langword="false"/>.
    /// </returns>
    /// <exception cref="JsonException">
    /// The number is outside the range of <typeparamref name="T"/>, or it has a fractional part and
    /// <typeparamref name="T"/> holds whole numbers only.
    /// </exception>
    public static bool TryGetNumber<T>(this ref Utf8JsonReader reader, out T value)
        where T : struct, INumber<T>
    {
        value = default;

        if (reader.TokenType != JsonTokenType.Number)
        {
            return false;
        }

        try
        {
            if (typeof(T) == typeof(decimal))
            {
                if (reader.TryGetDecimal(out var decimalValue))
                {
                    value = (T)(object)decimalValue;
                    return true;
                }

                return false;
            }

            if (!WholeNumbersOnly<T>.Value)
            {
                // Parsing as an integer loses the sign of -0. Parsing through double
                // can round twice for values just above or below a midpoint.
                var token = reader.HasValueSequence ? reader.ValueSequence.ToArray() : reader.ValueSpan;
                if (!T.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
                {
                    return false;
                }

                value = Finite(parsed);
                return true;
            }

            if (reader.TryGetInt64(out var int64Value))
            {
                value = Finite(T.CreateChecked(int64Value));
                return true;
            }

            if (reader.TryGetUInt64(out var uint64Value))
            {
                value = Finite(T.CreateChecked(uint64Value));
                return true;
            }

            // A fraction, an exponent or more than 64 bits requires an exact check.
            value = ReadWholeNumber<T>(ref reader);
            return true;
        }
        catch (OverflowException exception)
        {
            throw new JsonException("The number is outside the declared data type's range.", exception);
        }
    }

    // A JSON number is finite, so a result that is not has overflowed the type.
    private static T Finite<T>(T value)
        where T : struct, INumber<T>
    {
        return T.IsFinite(value) ? value : throw new OverflowException();
    }

    /// <summary>
    /// Reads the current number token into a whole-number type from its digits, so that no digit is
    /// rounded away.
    /// </summary>
    /// <exception cref="JsonException">The number has a fractional part.</exception>
    /// <exception cref="OverflowException">The number is outside the range of <typeparamref name="T"/>.</exception>
    private static T ReadWholeNumber<T>(ref Utf8JsonReader reader)
        where T : struct, INumber<T>
    {
        // The reader has checked the grammar: an optional sign, digits, an optional fraction and an
        // optional exponent.
        var token = reader.HasValueSequence ? reader.ValueSequence.ToArray() : reader.ValueSpan;

        var negative = token[0] == (byte)'-';

        if (negative)
        {
            token = token[1..];
        }

        var exponentIndex = token.IndexOfAny((byte)'e', (byte)'E');
        var mantissa = exponentIndex < 0 ? token : token[..exponentIndex];
        var exponent = exponentIndex < 0 ? 0 : ReadExponent(token[(exponentIndex + 1)..]);

        var pointIndex = mantissa.IndexOf((byte)'.');
        var integerDigits = pointIndex < 0 ? mantissa : mantissa[..pointIndex];
        var fractionDigits = pointIndex < 0 ? default : mantissa[(pointIndex + 1)..];

        // The number of leading digits, counted across both parts, that stand before the decimal
        // point once the exponent has moved it.
        var wholeDigitCount = integerDigits.Length + exponent;

        var magnitude = UInt128.Zero;
        var position = 0L;

        Accumulate(integerDigits, wholeDigitCount, ref magnitude, ref position);
        Accumulate(fractionDigits, wholeDigitCount, ref magnitude, ref position);

        // An exponent that moves the point past the last digit adds zeros. Zero needs none, and any
        // other value overflows after at most 39 of them.
        if (magnitude != UInt128.Zero)
        {
            for (; position < wholeDigitCount; position++)
            {
                magnitude = checked(magnitude * 10U);
            }
        }

        if (!negative)
        {
            return T.CreateChecked(magnitude);
        }

        var minimumMagnitude = (UInt128)Int128.MaxValue + UInt128.One;

        if (magnitude > minimumMagnitude)
        {
            throw new OverflowException();
        }

        return T.CreateChecked(magnitude == minimumMagnitude ? Int128.MinValue : -(Int128)magnitude);
    }

    private static void Accumulate(
        ReadOnlySpan<byte> digits,
        long wholeDigitCount,
        ref UInt128 magnitude,
        ref long position)
    {
        foreach (var digit in digits)
        {
            var digitValue = (uint)(digit - (byte)'0');

            if (position < wholeDigitCount)
            {
                magnitude = checked((magnitude * 10U) + digitValue);
            }
            else if (digitValue != 0)
            {
                throw new JsonException("Expected a whole number.");
            }

            position++;
        }
    }

    private static long ReadExponent(ReadOnlySpan<byte> text)
    {
        var negative = text[0] == (byte)'-';

        if (negative || text[0] == (byte)'+')
        {
            text = text[1..];
        }

        var exponent = 0L;

        foreach (var digit in text)
        {
            exponent = Math.Min((exponent * 10) + (digit - (byte)'0'), ExponentLimit);
        }

        return negative ? -exponent : exponent;
    }

    private static class WholeNumbersOnly<T>
        where T : struct, INumber<T>
    {
        // An integer type truncates one half to zero, which is a whole number; a fractional type keeps it.
        public static readonly bool Value = T.IsInteger(T.CreateTruncating(0.5));
    }
}
