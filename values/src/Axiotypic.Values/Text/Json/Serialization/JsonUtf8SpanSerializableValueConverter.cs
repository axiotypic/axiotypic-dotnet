// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using Axiotypic.Runtime.Helpers;
using CommunityToolkit.HighPerformance.Buffers;

namespace Axiotypic.Values.Text.Json.Serialization;

/// <summary>
/// Reads and writes <typeparamref name="TValue"/> as a JSON string or property name using the invariant culture.
/// Text must be well-formed UTF-8 and fit within <see cref="IUtf8SpanSerializable{TSelf}.MaxSerializedByteLength"/>.
/// </summary>
/// <remarks>
/// Writing an uninitialized instance throws <see cref="InvalidOperationException"/> if the text could not be read back.
/// If <typeparamref name="TValue"/> sets <see cref="ValueAttribute.RejectDefault"/>, it always throws.
/// </remarks>
public sealed class JsonUtf8SpanSerializableValueConverter<TValue, T> : JsonConverter<TValue>
    where T : IEquatable<T>, IUtf8SpanParsable<T>, IUtf8SpanFormattable
    where TValue : struct, IValue<TValue, T>, IUtf8SpanSerializable<TValue>
{
    /// <inheritdoc/>
    public override TValue Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return ReadCore(ref reader, JsonTokenType.String);
    }

    /// <inheritdoc/>
    public override TValue ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return ReadCore(ref reader, JsonTokenType.PropertyName);
    }

    private static TValue ReadCore(ref Utf8JsonReader reader, JsonTokenType expected)
    {
        if (reader.TokenType != expected)
        {
            throw new JsonException($"Could not convert {typeof(TValue).Name} value.");
        }

        var maxLength = TValue.MaxSerializedByteLength;

        var length = JsonEscapedValue.GetBufferLength<TValue>(ref reader, maxLength, utf8: true);
        if (!reader.HasValueSequence && !reader.ValueIsEscaped)
        {
            // CopyString validates the encoding on the other paths.
            if (!Utf8.IsValid(reader.ValueSpan))
            {
                throw new JsonException("Invalid JSON string encoding.");
            }

            return Parse(reader.ValueSpan);
        }

        var rented = SpanOwner<byte>.Empty;
        Span<byte> buffer = MemoryThresholds.CanStackalloc<byte>(length)
            ? stackalloc byte[length]
            : (rented = SpanOwner<byte>.Allocate(length)).Span;

        using (rented)
        {
            var bytes = JsonEscapedValue.CopyUtf8(ref reader, buffer);

            if (bytes > maxLength)
            {
                JsonEscapedValue.ThrowValueTooLong<TValue>();
            }

            return Parse(buffer[..bytes]);
        }
    }

    private static TValue Parse(ReadOnlySpan<byte> text)
    {
        return TValue.TryParse(text, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new JsonException($"Could not convert {typeof(TValue).Name} value.");
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, TValue value, JsonSerializerOptions options)
    {
        Write(writer, value, asPropertyName: false);
    }

    /// <inheritdoc/>
    public override void WriteAsPropertyName(Utf8JsonWriter writer, [DisallowNull] TValue value, JsonSerializerOptions options)
    {
        Write(writer, value, asPropertyName: true);
    }

    private static void Write(Utf8JsonWriter writer, TValue value, bool asPropertyName)
    {
        ArgumentNullException.ThrowIfNull(writer);

        // A custom formatter can accept a default that the wrapper rejects. The conversion checks it.
        _ = TValue.ConvertTo(value);

        var rented = SpanOwner<byte>.Empty;

        var length = TValue.MaxSerializedByteLength;

        Span<byte> buffer = MemoryThresholds.CanStackalloc<byte>(length)
            ? stackalloc byte[length]
            : (rented = SpanOwner<byte>.Allocate(length)).Span;

        using (rented)
        {
            if (!value.TryFormat(buffer, out var bytesWritten, default, CultureInfo.InvariantCulture))
            {
                ThrowHelper.ThrowFormatException($"Could not convert {typeof(TValue).Name} value.");
            }

            var text = buffer[..bytesWritten];
            if (!Utf8.IsValid(text))
            {
                throw new JsonException("The formatted value contains invalid UTF-8.");
            }

            // Parse the text, because IsValidValue can accept a default whose text cannot be read, or reject one whose text can.
            if (value.Equals(default) && !TValue.TryParse(text, CultureInfo.InvariantCulture, out _))
            {
                UninitializedValue.ThrowCannotWrite<TValue>();
            }

            if (asPropertyName)
            {
                writer.WritePropertyName(text);
            }
            else
            {
                writer.WriteStringValue(text);
            }
        }
    }
}
