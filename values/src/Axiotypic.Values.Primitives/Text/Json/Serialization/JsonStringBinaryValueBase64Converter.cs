// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Values.Primitives.Text.Json.Serialization;

/// <summary>
/// A <see cref="JsonConverter{T}"/> that reads and writes <see cref="BinaryValue"/> instances
/// as Base64-encoded JSON strings.
/// </summary>
public sealed class JsonStringBinaryValueBase64Converter : JsonConverter<BinaryValue>
{
    /// <summary>
    /// The default instance of the converter.
    /// </summary>
    public static readonly JsonStringBinaryValueBase64Converter Default = new();

    /// <inheritdoc/>
    public override BinaryValue Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("Expected BinaryValue encoded as Base64 string.");
        }

        var isEmpty = reader.HasValueSequence
            ? reader.ValueSequence.IsEmpty
            : reader.ValueSpan.IsEmpty;

        if (isEmpty)
        {
            return BinaryValue.Empty;
        }

        var bytes = reader.GetBytesFromBase64();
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
            writer.WriteBase64StringValue(value.AsSpan());
        }
    }
}
