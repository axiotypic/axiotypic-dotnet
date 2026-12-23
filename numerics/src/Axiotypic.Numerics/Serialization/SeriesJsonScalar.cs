// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using Axiotypic.Text.Json;

namespace Axiotypic.Numerics.Serialization;

// Columns, categories and labels use the same scalar encodings.
internal static class SeriesJsonScalar
{
    private const string NanLabel = "NAN";

    public static T ReadNumber<T>(ref Utf8JsonReader reader)
        where T : struct, INumber<T>
    {
        if (reader.TryGetNumber<T>(out var value, requireExactDecimal: true))
        {
            return value;
        }

        if (reader.TokenType == JsonTokenType.String && NumericsNumberHelper.IsKnownFloatingPointIeee754Type<T>())
        {
            if (ReadLiteral(ref reader) is double literal)
            {
                return T.CreateChecked(literal);
            }
        }

        throw new JsonException("Expected number value.");
    }

    public static TSelf ReadNaNumber<TSelf, T>(ref Utf8JsonReader reader)
        where T : struct, INumber<T>, IMinMaxValue<T>
        where TSelf : struct, INaNumber<TSelf, T>
    {
        return ReadNaNumber<TSelf, T>(ref reader, label: false);
    }

    public static TSelf ReadNaNumberLabel<TSelf, T>(ref Utf8JsonReader reader)
        where T : struct, INumber<T>, IMinMaxValue<T>
        where TSelf : struct, INaNumber<TSelf, T>
    {
        return ReadNaNumber<TSelf, T>(ref reader, label: true);
    }

    private static TSelf ReadNaNumber<TSelf, T>(ref Utf8JsonReader reader, bool label)
        where T : struct, INumber<T>, IMinMaxValue<T>
        where TSelf : struct, INaNumber<TSelf, T>
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return TSelf.Na;
        }

        if (!reader.TryGetNumber<T>(out var value))
        {
            if (reader.TokenType != JsonTokenType.String)
            {
                throw new JsonException("Expected number value.");
            }

            if (ReadLiteral(ref reader, allowNull: true) is not double literal)
            {
                throw new JsonException(label ? "Expected number value." : "Invalid string value for number.");
            }

            if (double.IsNaN(literal))
            {
                return TSelf.Na;
            }

            if (!NumericsNumberHelper.IsKnownFloatingPointIeee754Type<T>())
            {
                throw new JsonException(label ? "Expected number value." : "Invalid string value for number.");
            }

            value = T.CreateChecked(literal);
        }

        try
        {
            return TSelf.FromValue(value);
        }
        catch (ArgumentOutOfRangeException ex)
        {
            throw new JsonException(label ? "Invalid label value." : "Invalid series element value.", ex);
        }
    }

    private static double? ReadLiteral(ref Utf8JsonReader reader, bool allowNull = false)
    {
        // Each of the nine characters in "-Infinity" can occupy a six-byte Unicode escape.
        Span<char> buffer = stackalloc char[9 * 6];
        ReadOnlySpan<char> text = buffer[..CopyShortString(ref reader, buffer)];
        if (text.Equals(NaValue.NaValueLabel, StringComparison.OrdinalIgnoreCase)
            || text.Equals(NanLabel, StringComparison.OrdinalIgnoreCase)
            || (allowNull && text.Equals(SeriesValue.NullLabel, StringComparison.OrdinalIgnoreCase)))
        {
            return double.NaN;
        }

        if (text.Equals("Infinity", StringComparison.OrdinalIgnoreCase))
        {
            return double.PositiveInfinity;
        }

        return text.Equals("-Infinity", StringComparison.OrdinalIgnoreCase) ? double.NegativeInfinity : null;
    }

    private static int CopyShortString(ref Utf8JsonReader reader, scoped Span<char> buffer)
    {
        var bytes = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
        if (bytes > buffer.Length)
        {
            return 0;
        }

        try
        {
            return reader.CopyString(buffer);
        }
        catch (InvalidOperationException ex)
        {
            throw new JsonException("Invalid string encoding.", ex);
        }
    }

    public static char ReadChar(ref Utf8JsonReader reader)
    {
        Span<char> buffer = stackalloc char[6];
        if (reader.TokenType != JsonTokenType.String || CopyShortString(ref reader, buffer) != 1)
        {
            throw new JsonException("Expected non-null string with single character.");
        }

        return buffer[0];
    }

    public static NaValue<char> ReadNaChar(ref Utf8JsonReader reader)
    {
        return reader.TokenType == JsonTokenType.Null ? NaValue<char>.Na : ReadChar(ref reader);
    }

    public static string ReadString(ref Utf8JsonReader reader)
    {
        return reader.TokenType == JsonTokenType.String
            ? reader.GetText()!
            : throw new JsonException("Expected non-null string value.");
    }

    public static NaValue<string> ReadNaString(ref Utf8JsonReader reader)
    {
        return reader.TokenType switch
        {
            JsonTokenType.Null => NaValue<string>.Na,
            JsonTokenType.String => reader.GetText()!,
            _ => throw new JsonException("Expected string or null value."),
        };
    }

    public static bool ReadBoolean(ref Utf8JsonReader reader)
    {
        return reader.TokenType switch
        {
            JsonTokenType.True => true,
            JsonTokenType.False => false,
            _ => throw new JsonException("Expected boolean value."),
        };
    }

    public static NaValue<bool> ReadNaBoolean(ref Utf8JsonReader reader)
    {
        return reader.TokenType switch
        {
            JsonTokenType.Null => NaValue<bool>.Na,
            JsonTokenType.True => true,
            JsonTokenType.False => false,
            _ => throw new JsonException("Expected boolean or null value."),
        };
    }

    public static DateTime ReadDateTime(ref Utf8JsonReader reader)
    {
        return reader.TokenType == JsonTokenType.String && reader.TryGetDateTime(out var value)
            ? value
            : throw new JsonException("Expected valid DateTime string.");
    }

    public static NaValue<DateTime> ReadNaDateTime(ref Utf8JsonReader reader)
    {
        return reader.TokenType switch
        {
            JsonTokenType.Null => NaValue<DateTime>.Na,
            JsonTokenType.String when reader.TryGetDateTime(out var value) => value,
            _ => throw new JsonException("Expected valid DateTime string or null."),
        };
    }

    public static DateTimeOffset ReadDateTimeOffset(ref Utf8JsonReader reader)
    {
        return reader.TokenType == JsonTokenType.String && reader.TryGetDateTimeOffset(out var value)
            ? value
            : throw new JsonException("Expected valid DateTimeOffset string.");
    }

    public static NaValue<DateTimeOffset> ReadNaDateTimeOffset(ref Utf8JsonReader reader)
    {
        return reader.TokenType switch
        {
            JsonTokenType.Null => NaValue<DateTimeOffset>.Na,
            JsonTokenType.String when reader.TryGetDateTimeOffset(out var value) => value,
            _ => throw new JsonException("Expected valid DateTimeOffset string or null."),
        };
    }
}
