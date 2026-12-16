// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Values.Primitives;
using Axiotypic.Values.Primitives.Runtime.Helpers;
using CommunityToolkit.HighPerformance.Buffers;

namespace Axiotypic.Values.Text.Json.Serialization;

/// <summary>
/// A <see cref="JsonConverter{T}"/> that reads and writes <typeparamref name="TValue"/> as a JSON string,
/// using <see cref="ISpanParsable{TSelf}"/> and <see cref="ISpanFormattable"/> on the value to parse and
/// format characters within stack- or pool-allocated buffers. The decoded value is limited by
/// <see cref="ISpanSerializable{TSelf}.MaxSerializedCharLength"/>.
/// </summary>
public sealed class JsonSpanSerializableValueConverter<TValue, T> : JsonConverter<TValue>
    where T : IEquatable<T>, ISpanParsable<T>, ISpanFormattable
    where TValue : struct, IValue<TValue, T>, ISpanSerializable<TValue>
{
    /// <summary>
    /// A shared default instance of the converter.
    /// </summary>
    public static readonly JsonSpanSerializableValueConverter<TValue, T> Default = new();

    /// <inheritdoc/>
    public override TValue Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException($"Could not convert {typeof(TValue).Name} value.");
        }

        var maxLength = TValue.MaxSerializedCharLength;

        var valueLength = reader.HasValueSequence
            ? checked((int)reader.ValueSequence.Length)
            : reader.ValueSpan.Length;

        // Escaped UTF-8 bytes can exceed the decoded character count. Reject only values that
        // cannot fit, then check the actual length after decoding.
        if (JsonEscapedValue.CannotFit(valueLength, maxLength))
        {
            ThrowValueTooLong();
        }

        // Decoding never yields more characters than the wire form has bytes, so a buffer that long
        // always holds the result; the guard above keeps that within `MaxDecodeRatio` times the
        // type's limit.
        var length = Math.Max(maxLength, valueLength);
        var rented = SpanOwner<char>.Empty;

        // Stack allocate if we can, otherwise get an array of size >= `length` from the `ArrayPool`
        // (via `SpanOwner`).
        Span<char> buffer = MemoryThresholds.CanStackalloc<char>(length)
            ? stackalloc char[length]
            : (rented = SpanOwner<char>.Allocate(length)).Span;

        using (rented)
        {
            var chars = reader.CopyString(buffer);

            if (chars > maxLength)
            {
                ThrowValueTooLong();
            }

            var span = buffer[..chars];

            var success = TValue.TryParse(span, CultureInfo.InvariantCulture, out var value);

            return success switch
            {
                true => value,
                // The value is left out because it may be personal data.
                _ => throw new JsonException($"Could not convert {typeof(TValue).Name} value.")
            };
        }
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, TValue value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        var rented = SpanOwner<char>.Empty;

        var length = TValue.MaxSerializedCharLength;

        Span<char> buffer = MemoryThresholds.CanStackalloc<char>(length)
            ? stackalloc char[length]
            : (rented = SpanOwner<char>.Allocate(length)).Span;

        using (rented)
        {
            if (value.TryFormat(buffer, out var charsWritten, default, CultureInfo.InvariantCulture))
            {
                writer.WriteStringValue(buffer[..charsWritten]);
            }
            else
            {
                throw new FormatException($"Could not convert {typeof(TValue).Name} value: {value}");
            }
        }
    }

    // JsonException lets ASP.NET Core model binding treat an oversized input as invalid JSON.
    [DoesNotReturn]
    private static void ThrowValueTooLong()
    {
        throw new JsonException($"Could not convert {typeof(TValue).Name} value: value was too long.");
    }
}
