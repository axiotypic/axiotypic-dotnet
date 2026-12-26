// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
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

        var rawLength = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
        if (rawLength > int.MaxValue)
        {
            throw new JsonException("The hexadecimal string is too long.");
        }

        var length = (int)rawLength;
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
        if (hex.Length % 2 == 0)
        {
            var bytes = new byte[hex.Length / 2];
            if (Convert.FromHexString(hex, bytes, out _, out _) == OperationStatus.Done)
            {
                return BinaryValue.CreateUnsafe(bytes);
            }
        }

        // Preserve the reader's exception for malformed UTF-8 without allocating a string for bad hex.
        if (!Utf8.IsValid(hex))
        {
            _ = reader.GetString();
        }

        throw new JsonException("Expected BinaryValue encoded as Hex string.");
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
