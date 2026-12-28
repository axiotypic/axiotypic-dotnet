// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Text.Json;

namespace Axiotypic.Text.Json;

/// <summary>
/// Reads numeric values for the JSON converters.
/// </summary>
internal static class Utf8JsonNumberReader
{
    // Even the longest span of digits cannot offset a larger exponent into UInt128 range.
    private const long ExponentLimit = (long)int.MaxValue + 40;

    /// <summary>
    /// Attempts to read the current JSON number token as a value of type <typeparamref name="T"/>.
    /// Whole numbers must be exact. A binary floating-point type takes the nearest value it can hold, which must
    /// be finite.
    /// </summary>
    /// <param name="reader">The reader, on the token to read.</param>
    /// <param name="value">The number, or zero if the method returns <see langword="false"/>.</param>
    /// <param name="requireExactDecimal">
    /// Whether a <see cref="decimal"/> must hold the number exactly. If not, it is rounded to fit.
    /// </param>
    /// <returns>
    /// <see langword="false"/> if the current token is not a number, or if a <see cref="decimal"/> that need not be
    /// exact is out of range; otherwise, <see langword="true"/>.
    /// </returns>
    /// <exception cref="JsonException">
    /// The number is outside the range of <typeparamref name="T"/>, or it has a fractional part and
    /// <typeparamref name="T"/> holds whole numbers only. A <see cref="decimal"/> that must be exact also throws if it
    /// cannot hold the number.
    /// </exception>
    public static bool TryGetNumber<T>(this ref Utf8JsonReader reader, out T value, bool requireExactDecimal = false)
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
                if (requireExactDecimal)
                {
                    value = ReadExactNumber<T>(ref reader);
                    return true;
                }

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
            value = ReadExactNumber<T>(ref reader);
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
    /// Reads the current number token as an integer or decimal from its digits, so that no digit is
    /// rounded away.
    /// </summary>
    /// <exception cref="JsonException">The type cannot represent the fractional part.</exception>
    /// <exception cref="OverflowException">The number is outside the range of <typeparamref name="T"/>.</exception>
    private static T ReadExactNumber<T>(ref Utf8JsonReader reader)
        where T : struct, INumber<T>
    {
        // The reader has checked the grammar: an optional sign, digits, an optional fraction and an
        // optional exponent.
        var token = reader.HasValueSequence ? reader.ValueSequence.ToArray() : reader.ValueSpan;
        return ReadExactDigits<T>(token);
    }

    // Callers must first validate the number syntax and normalize signs and the decimal point to ASCII.
    internal static T ReadExactDigits<T>(ReadOnlySpan<byte> token) where T : struct, INumber<T>
    {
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

        // Find the minimum exact scale before accumulating the coefficient. Including all
        // written zeros up front could overflow even when the value fits.
        var scale = 0L;
        var writtenScale = 0L;
        if (typeof(T) == typeof(decimal))
        {
            writtenScale = Math.Clamp(fractionDigits.Length - exponent, 0, 28);
            var significantFraction = fractionDigits.TrimEnd((byte)'0');
            var end = significantFraction.IsEmpty
                ? integerDigits.TrimEnd((byte)'0').Length
                : integerDigits.Length + significantFraction.Length;

            if (end == 0)
            {
                return (T)(object)new decimal(0, 0, 0, negative, (byte)writtenScale);
            }

            scale = Math.Max(0, end - wholeDigitCount);
            if (scale > 28)
            {
                throw new JsonException("The number cannot be represented exactly as a decimal.");
            }

            wholeDigitCount += scale;
        }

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

        if (typeof(T) == typeof(decimal))
        {
            var maxCoefficient = (UInt128)decimal.MaxValue;
            if (magnitude > maxCoefficient)
            {
                throw new OverflowException();
            }

            // Restore trailing zeros up to the written scale while the coefficient fits in 96 bits.
            while (scale < writtenScale && magnitude <= maxCoefficient / 10U)
            {
                magnitude *= 10U;
                scale++;
            }

            var number = new decimal((int)magnitude, (int)(magnitude >> 32), (int)(magnitude >> 64), negative, (byte)scale);
            return (T)(object)number;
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
