// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Buffers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Values.Primitives.Text.Json.Serialization;

/// <summary>
/// A <see cref="JsonConverter{T}"/> that reads and writes <see cref="BinaryValue"/> instances
/// as lowercase hexadecimal-encoded JSON strings.
/// </summary>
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

        var isEmpty = reader.HasValueSequence
            ? reader.ValueSequence.IsEmpty
            : reader.ValueSpan.IsEmpty;

        if (isEmpty)
        {
            return BinaryValue.Empty;
        }

        var hex = reader.GetString()!;
        var bytes = new byte[hex.Length / 2];

        // The non-throwing overload: the string overload's FormatException would escape request body
        // binding as a 500 rather than a 400. An odd length is reported as NeedMoreData.
        if (Convert.FromHexString(hex, bytes, out _, out _) != OperationStatus.Done)
        {
            throw new JsonException("Expected BinaryValue encoded as Hex string.");
        }

        return BinaryValue.CreateUnsafe(bytes);
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, BinaryValue value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        if (value == BinaryValue.Empty)
        {
            writer.WriteStringValue(string.Empty);
        }
        else
        {
            writer.WriteStringValue(Convert.ToHexStringLower(value.AsSpan()));
        }
    }
}
