// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Values.Text.Json.Serialization;

internal static class JsonEscapedValue
{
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

    public static void ThrowValueTooLong<TValue>()
    {
        throw new JsonException($"Could not convert {typeof(TValue).Name} value: value was too long.");
    }
}
