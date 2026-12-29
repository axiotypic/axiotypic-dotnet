// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>
/// JSON converter for the type-erased <see cref="ReadOnlyValueLabelCollection"/>.
/// Reads a snapshot using the embedded data-type tag; writes through <see cref="ValueLabelCollectionJsonWriter"/>.
/// </summary>
public class ReadOnlyValueLabelCollectionJsonConverter : JsonConverter<ReadOnlyValueLabelCollection>
{
    /// <inheritdoc />
    public override ReadOnlyValueLabelCollection Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var labels = ValueLabelCollectionJsonReader.ReadLabels(ref reader)
            ?? throw new JsonException("Label data type and values must be specified.");
        return labels.ToReadOnly();
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, ReadOnlyValueLabelCollection value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        ValueLabelCollectionJsonWriter.WriteCollection(writer, value, options);
    }
}
