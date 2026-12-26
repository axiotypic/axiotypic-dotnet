// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using Axiotypic.Runtime.Helpers;
using CommunityToolkit.HighPerformance.Buffers;

namespace Axiotypic.Text.Json.Serialization;

/// <summary>
/// Reads and writes JSON strings as UTF-8. Malformed UTF-8 raises a <see cref="JsonException"/>.
/// </summary>
public abstract class ByteWritingJsonConverter<TValue> : JsonConverter<TValue>
    where TValue : IUtf8SpanFormattable, IUtf8SpanParsable<TValue>
{
    /// <summary>
    /// Returns the maximum number of UTF-8 bytes required to format <paramref name="value"/>.
    /// </summary>
    protected abstract int GetMaxByteCountToWrite(TValue value);

    private protected virtual int MaxByteCountToRead => int.MaxValue;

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

        var limit = MaxByteCountToRead;
        var rawLength = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
        // The JSON escape for one ASCII byte can occupy six bytes on the wire.
        if (rawLength > int.MaxValue || rawLength > (reader.ValueIsEscaped ? 6L * limit : limit))
        {
            ThrowCannotRead();
        }

        if (!reader.ValueIsEscaped && !reader.HasValueSequence)
        {
            // CopyString checks UTF-8 on the segmented and escaped paths below.
            if (Utf8.IsValid(reader.ValueSpan) && TryParse(reader.ValueSpan, out var direct))
            {
                return direct;
            }

            ThrowCannotRead();
        }

        var length = (int)rawLength;
        var rented = SpanOwner<byte>.Empty;
        var buffer = MemoryThresholds.CanStackalloc<byte>(length)
            ? stackalloc byte[length]
            : (rented = SpanOwner<byte>.Allocate(length)).Span;

        using (rented)
        {
            int written;
            try
            {
                written = reader.CopyString(buffer);
            }
            catch (InvalidOperationException ex)
            {
                // CopyString validates UTF-8 when joining segments and decoding escapes.
                throw new JsonException("Invalid JSON string encoding.", ex);
            }

            if (written <= limit && TryParse(buffer[..written], out var value))
            {
                return value;
            }

            ThrowCannotRead();
            return default;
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
                var text = output[..bytesWritten];
                if (!Utf8.IsValid(text))
                {
                    throw new JsonException("The formatted value contains invalid UTF-8.");
                }

                writer.WriteStringValue(text);
            }
            else
            {
                ThrowHelper.ThrowFormatException($"Could not convert {typeof(TValue).Name} value.");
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
