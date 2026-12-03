// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// JSON converter for the type-erased <see cref="ValueLabelCollection"/>.
/// Reads the embedded data-type tag and writes through <see cref="ValueLabelCollectionJsonWriter"/>.
/// </summary>
public class ValueLabelCollectionJsonConverter : JsonConverter<ValueLabelCollection>
{
    /// <inheritdoc />
    public override ValueLabelCollection Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return ValueLabelCollectionJsonReader.ReadLabels(ref reader)
            ?? throw new JsonException("Label data type and values must be specified.");
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, ValueLabelCollection value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        ValueLabelCollectionJsonWriter.WriteCollection(writer, value, options);
    }
}
