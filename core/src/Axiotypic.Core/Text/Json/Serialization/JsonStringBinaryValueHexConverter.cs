// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Runtime.Helpers;
using CommunityToolkit.HighPerformance.Buffers;

namespace Axiotypic.Text.Json.Serialization;

/// <summary>
/// A <see cref="JsonConverter{T}"/> that reads and writes <see cref="BinaryValue"/> instances
/// as lowercase hexadecimal-encoded JSON strings.
/// </summary>
/// <remarks>Reading accepts uppercase digits too.</remarks>
public sealed class JsonStringBinaryValueHexConverter : JsonConverter<BinaryValue>
{
    /// <summary>
    /// The default instance of the converter.
    /// </summary>
    public static readonly JsonStringBinaryValueHexConverter Default = new();

    /// <inheritdoc/>
    public override BinaryValue Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("Expected BinaryValue encoded as Hex string.");
        }

        if (!reader.ValueIsEscaped && !reader.HasValueSequence)
        {
            return Decode(reader.ValueSpan, in reader);
        }

        var length = checked((int)(reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length));
        var rented = SpanOwner<byte>.Empty;
        var buffer = MemoryThresholds.CanStackalloc<byte>(length)
            ? stackalloc byte[length]
            : (rented = SpanOwner<byte>.Allocate(length)).Span;

        using (rented)
        {
            return Decode(buffer[..reader.CopyString(buffer)], in reader);
        }
    }

    private static BinaryValue Decode(ReadOnlySpan<byte> hex, in Utf8JsonReader reader)
    {
        var bytes = new byte[hex.Length / 2];

        // The non-throwing overload: the string overload's FormatException would escape request body
        // binding as a 500 rather than a 400. An odd length is reported as NeedMoreData.
        if (Convert.FromHexString(hex, bytes, out _, out _) != OperationStatus.Done)
        {
            // Text that is not valid UTF-8 has its own exception, which this throws.
            _ = reader.GetString();

            throw new JsonException("Expected BinaryValue encoded as Hex string.");
        }

        return BinaryValue.CreateUnsafe(bytes);
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, BinaryValue value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        var length = checked(value.Length * 2);
        var rented = SpanOwner<byte>.Empty;
        var buffer = MemoryThresholds.CanStackalloc<byte>(length)
            ? stackalloc byte[length]
            : (rented = SpanOwner<byte>.Allocate(length)).Span;

        using (rented)
        {
            _ = Convert.TryToHexStringLower(value.AsSpan(), buffer, out _);
            writer.WriteStringValue(buffer);
        }
    }
}
