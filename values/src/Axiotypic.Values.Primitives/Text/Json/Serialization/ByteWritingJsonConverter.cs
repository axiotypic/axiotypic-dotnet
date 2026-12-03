// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.HighPerformance.Buffers;
using Axiotypic.Values.Primitives.Runtime.Helpers;

namespace Axiotypic.Values.Primitives.Text.Json.Serialization;

/// <summary>
/// Base implementation for a <see cref="JsonConverter"/> that reads and writes values from <see cref="byte"/> buffers.
/// </summary>
public abstract class ByteWritingJsonConverter<TValue> : JsonConverter<TValue>
    where TValue : IUtf8SpanFormattable, IUtf8SpanParsable<TValue>
{
    /// <summary>
    /// Returns the maximum number of UTF-8 bytes required to format <paramref name="value"/>.
    /// </summary>
    protected abstract int GetMaxByteCountToWrite(TValue value);

    /// <summary>
    /// Attempts to parse a <typeparamref name="TValue"/> from the supplied UTF-8 data.
    /// </summary>
    protected abstract bool TryParse(ReadOnlySpan<byte> data, [MaybeNullWhen(false)] out TValue value);

    /// <summary>
    /// Attempts to format <paramref name="value"/> as UTF-8 into <paramref name="data"/>.
    /// </summary>
    protected abstract bool TryFormat(TValue value, Span<byte> data, out int bytesWritten);

    /// <inheritdoc/>
    public override TValue Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            ThrowCannotRead();
        }

        if (reader.ValueIsEscaped)
        {
            return ReadEscaped(ref reader);
        }

        return ReadUnescaped(ref reader);

        TValue ReadUnescaped(ref Utf8JsonReader reader)
        {
            var bytes = reader.HasValueSequence
                ? reader.ValueSequence.ToArray()
                : reader.ValueSpan;

            if (TryParse(bytes, out var value))
            {
                return value;
            }

            ThrowCannotRead();
            return default;
        }

        TValue ReadEscaped(ref Utf8JsonReader reader)
        {
            var rented = SpanOwner<byte>.Empty;

            var length = reader.HasValueSequence
                ? (int)reader.ValueSequence.Length
                : reader.ValueSpan.Length;

            var buffer = MemoryThresholds.CanStackalloc<byte>(length)
                ? stackalloc byte[length]
                : (rented = SpanOwner<byte>.Allocate(length)).Span;

            using (rented)
            {
                var written = reader.CopyString(buffer);

                if (TryParse(buffer[..written], out var value))
                {
                    return value;
                }

                ThrowCannotRead();
                return default;
            }
        }
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, TValue value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        var byteCount = GetMaxByteCountToWrite(value);

        if (byteCount < 1)
        {
            writer.WriteStringValue(string.Empty);
            return;
        }

        var rented = SpanOwner<byte>.Empty;

        var output = MemoryThresholds.CanStackalloc<byte>(byteCount)
            ? stackalloc byte[byteCount]
            : (rented = SpanOwner<byte>.Allocate(byteCount)).Span;

        using (rented)
        {
            if (TryFormat(value, output, out var bytesWritten))
            {
                writer.WriteStringValue(output[..bytesWritten]);
            }
            else
            {
                ThrowHelper.ThrowFormatException($"Could not convert {typeof(TValue).Name} value: {value}");
            }
        }
    }

    // JsonException (not FormatException) so ASP.NET Core body binding answers 400 rather than 500:
    // the unparseable value came off the wire. The value is left out because it may be personal data.
    [DoesNotReturn]
    private static void ThrowCannotRead()
    {
        throw new JsonException($"Could not convert {typeof(TValue).Name} value.");
    }
}
