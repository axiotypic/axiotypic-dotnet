// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Buffers;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Values.Primitives.Text.Json.Serialization;

/// <summary>
/// A <see cref="JsonConverter{T}"/> for fixed-size ASCII character struct types that implement
/// <see cref="IUtf8SpanSerializable{T}"/>, reading and writing values as JSON strings.
/// </summary>
public sealed class JsonStringAsciiCharNConverter<T> : JsonConverter<T> where T : struct, IUtf8SpanSerializable<T>
{
    /// <inheritdoc/>
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        Debug.Assert(T.MaxSerializedByteLength <= 8);

        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException($"The JSON value is not a valid {typeof(T).Name}.");
        }

        if (!reader.ValueIsEscaped && !reader.HasValueSequence)
        {
            if (T.TryParse(reader.ValueSpan, CultureInfo.InvariantCulture, out var directValue))
            {
                return directValue;
            }

            throw new JsonException($"The JSON value is not a valid {typeof(T).Name}.");
        }

        var rawLength = reader.HasValueSequence
            ? reader.ValueSequence.Length
            : reader.ValueSpan.Length;

        if (rawLength > T.MaxSerializedByteLength * 6)
        {
            throw new JsonException($"The JSON value is not a valid {typeof(T).Name}.");
        }

        Span<byte> unescaped = stackalloc byte[T.MaxSerializedByteLength * 6];
        var written = reader.CopyString(unescaped);

        if (T.TryParse(unescaped[..written], CultureInfo.InvariantCulture, out var value))
        {
            return value;
        }

        // JsonException so ASP.NET Core body binding answers 400 rather than 500.
        throw new JsonException($"The JSON value is not a valid {typeof(T).Name}.");
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        Debug.Assert(T.MaxSerializedByteLength <= 8);

        Span<byte> buffer = stackalloc byte[T.MaxSerializedByteLength];

        if (!value.TryFormat(buffer, out var bytesWritten, default, CultureInfo.InvariantCulture))
        {
            ThrowHelper.ThrowFormatException($"The value is not a valid {typeof(T).Name}.");
        }

        Debug.Assert(bytesWritten <= T.MaxSerializedByteLength);

        writer.WriteStringValue(buffer[..bytesWritten]);
    }
}
