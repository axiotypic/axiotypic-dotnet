// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Values.Text.Json.Serialization;

internal static class JsonEscapedValue
{
    // The most characters to read for a type that ignores white space around its text. This leaves ample
    // room for padding around the longest value.
    public const int MaxPaddedLength = 1024;

    // CopyString never emits more UTF-16 code units or UTF-8 bytes than the raw token's byte count.
    // A single escaped code unit can take six bytes (\u0041), or three bytes in unescaped UTF-8.
    public static int GetBufferLength<TValue>(ref Utf8JsonReader reader, int limit, bool utf8)
    {
        var length = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
        var ratio = reader.ValueIsEscaped ? 6 : utf8 ? 1 : 3;

        if (length > int.MaxValue || length > (long)limit * ratio)
        {
            ThrowValueTooLong<TValue>();
        }

        return (int)length;
    }

    // The reader reports malformed Unicode as an invalid operation. A converter should report bad JSON
    // even when called directly, outside JsonSerializer.
    public static int CopyUtf8(ref Utf8JsonReader reader, scoped Span<byte> buffer)
    {
        try
        {
            return reader.CopyString(buffer);
        }
        catch (InvalidOperationException ex)
        {
            throw new JsonException("Invalid JSON string encoding.", ex);
        }
    }

    public static string GetPaddedString<TValue>(ref Utf8JsonReader reader)
    {
        _ = GetBufferLength<TValue>(ref reader, MaxPaddedLength, utf8: false);
        string value;
        try
        {
            value = reader.GetString()!;
        }
        catch (InvalidOperationException ex)
        {
            throw new JsonException("Invalid JSON string encoding.", ex);
        }

        if (value.Length > MaxPaddedLength)
        {
            ThrowValueTooLong<TValue>();
        }

        return value;
    }

    public static void ThrowValueTooLong<TValue>()
    {
        throw new JsonException($"Could not convert {typeof(TValue).Name} value: value was too long.");
    }
}
