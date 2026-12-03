// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Text.Json;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// Reads numeric values for the series and category converters.
/// </summary>
internal static class NumericsUtf8JsonReaderExtensions
{
    // Far beyond the 39 digits of a UInt128, so nothing is lost by stopping here.
    private const int ExponentLimit = 1_000_000;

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

            if (WholeNumbersOnly<T>.Value)
            {
                // A whole number written with a fraction or an exponent, such as 1.0 or 1e3, or one
                // with more digits than a 64-bit integer. A double holds 53 bits, so reading it through
                // one could hide a fraction or bring a value just outside the range back inside it.
                value = ReadWholeNumber<T>(ref reader);
                return true;
            }

            if (reader.TryGetDouble(out var doubleValue))
            {
                value = Finite(T.CreateChecked(doubleValue));
                return true;
            }
        }
        catch (OverflowException exception)
        {
            throw new JsonException("The number is outside the declared data type's range.", exception);
        }

        return false;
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
        var wholeDigitCount = integerDigits.Length + (long)exponent;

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

    private static int ReadExponent(ReadOnlySpan<byte> text)
    {
        var negative = text[0] == (byte)'-';

        if (negative || text[0] == (byte)'+')
        {
            text = text[1..];
        }

        var exponent = 0;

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
