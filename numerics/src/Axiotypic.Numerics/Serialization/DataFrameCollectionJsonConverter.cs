// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// JSON converter for <see cref="DataFrameCollection"/>. Reads/writes as
/// <c>{ "name": ..., "frames": [ DataFrame, DataFrame, ... ] }</c> using
/// <see cref="DataFrameJsonConverter"/> for each frame.
/// </summary>
public class DataFrameCollectionJsonConverter : JsonConverter<DataFrameCollection>
{
    /// <summary>The default instance used by the source-generated JSON pipeline.</summary>
    public static readonly DataFrameCollectionJsonConverter Default = new();

    /// <inheritdoc />
    public override bool CanConvert(Type typeToConvert)
    {
        Debug.Assert(typeToConvert is not null);
        return typeToConvert.IsAssignableTo(typeof(DataFrameCollection));
    }

    /// <inheritdoc />
    public override DataFrameCollection Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var (name, frames) = DataFrameJsonReader.Read(
            ref reader, options, NumericsPropertyNames.Frames, DataFrameJsonConverter.Default);
        return new DataFrameCollection(frames, name);
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, DataFrameCollection value, JsonSerializerOptions options)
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
            DataFrameJsonConverter.Default.Write(writer, frame, options);
        }

        writer.WriteEndArray();

        writer.WriteEndObject();
    }
}
