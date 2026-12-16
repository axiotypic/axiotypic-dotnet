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
/// using <see cref="IUtf8SpanParsable{TSelf}"/> and <see cref="IUtf8SpanFormattable"/> on the value to
/// parse and format UTF-8 bytes within stack- or pool-allocated buffers. The decoded value is limited
/// by <see cref="IUtf8SpanSerializable{TSelf}.MaxSerializedByteLength"/>. Also supports use as a JSON property name.
/// </summary>
public sealed class JsonUtf8SpanSerializableValueConverter<TValue, T> : JsonConverter<TValue>
    where T : IEquatable<T>, IUtf8SpanParsable<T>, IUtf8SpanFormattable
    where TValue : struct, IValue<TValue, T>, IUtf8SpanSerializable<TValue>
{
    /// <inheritdoc/>
    public override TValue Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType is not (JsonTokenType.String or JsonTokenType.PropertyName))
        {
            throw new JsonException($"Could not convert {typeof(TValue).Name} value");
        }

        var maxLength = TValue.MaxSerializedByteLength;

        var valueLength = reader.HasValueSequence
            ? checked((int)reader.ValueSequence.Length)
            : reader.ValueSpan.Length;

        // Escaped UTF-8 bytes can exceed the decoded byte count. Reject only values that
        // cannot fit, then check the actual length after decoding.
        if (JsonEscapedValue.CannotFit(valueLength, maxLength))
        {
            ThrowValueTooLong();
        }

        // Decoding never grows a value, so a buffer the length of the wire form always holds the
        // result; the guard above keeps that within `MaxDecodeRatio` times the type's limit.
        var length = Math.Max(maxLength, valueLength);
        var rented = SpanOwner<byte>.Empty;

        // Stack allocate if we can, otherwise get an array of size >= `length` from the `ArrayPool`
        // (via `SpanOwner`).
        Span<byte> buffer = MemoryThresholds.CanStackalloc<byte>(length)
            ? stackalloc byte[length]
            : (rented = SpanOwner<byte>.Allocate(length)).Span;

        using (rented)
        {
            var bytes = reader.CopyString(buffer);

            if (bytes > maxLength)
            {
                ThrowValueTooLong();
            }

            var success = TValue.TryParse(buffer[..bytes], CultureInfo.InvariantCulture, out var value);

            return success switch
            {
                true => value,
                _ => throw new JsonException($"Could not convert {typeof(TValue).Name} value")
            };
        }
    }

    /// <inheritdoc/>
    public override TValue ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return Read(ref reader, typeToConvert, options);
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, TValue value, JsonSerializerOptions options)
    {
        Write(writer, value, options, false);
    }

    /// <inheritdoc/>
    public override void WriteAsPropertyName(Utf8JsonWriter writer, [DisallowNull] TValue value, JsonSerializerOptions options)
    {
        Write(writer, value, options, true);
    }

    private void Write(Utf8JsonWriter writer, TValue value, JsonSerializerOptions options, bool asPropertyName = false)
    {
        ArgumentNullException.ThrowIfNull(writer);

        var rented = SpanOwner<byte>.Empty;

        var length = TValue.MaxSerializedByteLength;

        Span<byte> buffer = MemoryThresholds.CanStackalloc<byte>(length)
            ? stackalloc byte[length]
            : (rented = SpanOwner<byte>.Allocate(length)).Span;

        using (rented)
        {
            if (value.TryFormat(buffer, out var bytesWritten, default, CultureInfo.InvariantCulture))
            {
                if (asPropertyName)
                {
                    writer.WritePropertyName(buffer[..bytesWritten]);
                }
                else
                {
                    writer.WriteStringValue(buffer[..bytesWritten]);
                }
            }
            else
            {
                ThrowHelper.ThrowFormatException(
                    $"Could not convert {typeof(TValue).Name} value: {value}");
            }
        }
    }

    // JsonException (not FormatException) so ASP.NET Core model binding translates the failure to a
    // 400 Bad Request rather than a 500 — the oversized value came off the wire.
    [DoesNotReturn]
    private static void ThrowValueTooLong()
    {
        throw new JsonException($"Could not convert {typeof(TValue).Name} value: value was too long.");
    }
}
