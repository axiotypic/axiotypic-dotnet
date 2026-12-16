// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// JSON converter for <see cref="ReadOnlyDataFrameCollection"/>. Preserves unnamed columns in each frame.
/// </summary>
public class ReadOnlyDataFrameCollectionJsonConverter : JsonConverter<ReadOnlyDataFrameCollection>
{
    /// <inheritdoc />
    public override bool CanConvert(Type typeToConvert)
    {
        Debug.Assert(typeToConvert is not null);
        return typeToConvert.IsAssignableTo(typeof(ReadOnlyDataFrameCollection));
    }

    /// <inheritdoc />
    public override ReadOnlyDataFrameCollection Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var (name, frames) = DataFrameJsonReader.Read(
            ref reader, options, NumericsPropertyNames.Frames, ReadOnlyDataFrameJsonConverter.Default);
        return new ReadOnlyDataFrameCollection(frames.AsReadOnly(), name);
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, ReadOnlyDataFrameCollection value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);

        writer.WriteStartObject();

        if (value.Name is not null)
        {
            writer.WriteString(NumericsPropertyNames.Name, value.Name);
        }

        writer.WritePropertyName(NumericsPropertyNames.Frames);

        writer.WriteStartArray();

        foreach (var frame in value)
        {
            ReadOnlyDataFrameJsonConverter.Default.Write(writer, frame, options);
        }

        writer.WriteEndArray();

        writer.WriteEndObject();
    }
}
