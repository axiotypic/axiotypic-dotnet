// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>
/// JSON converter for <see cref="DataFrameCollection"/>. Reads/writes as
/// <c>{ "name": ..., "frames": [ DataFrame, DataFrame, ... ] }</c>, with each frame in
/// the form that <see cref="DataFrameJsonConverter"/> uses.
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
            ref reader, options, DataFramePropertyNames.Frames, DataFrameJsonConverter.Default);
        return new DataFrameCollection(frames, name);
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, DataFrameCollection value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);

        DataFrameJsonWriter.WriteCollection(writer, value.Name, value, options);
    }
}
