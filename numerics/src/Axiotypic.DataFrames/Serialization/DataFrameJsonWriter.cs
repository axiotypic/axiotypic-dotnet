// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>
/// JSON serialization helper for <see cref="IReadOnlyDataFrame"/>. Writes
/// <c>{ "name": ..., "col": [ Series, Series, ... ] }</c>. Each column is
/// emitted via <see cref="SeriesJsonWriter"/>.
/// </summary>
public static class DataFrameJsonWriter
{
    /// <summary>Writes <paramref name="value"/> to <paramref name="writer"/>.</summary>
    /// <exception cref="ArgumentNullException">Either <paramref name="writer"/> or <paramref name="value"/> is <see langword="null"/>.</exception>
    public static void Write(Utf8JsonWriter writer, IReadOnlyDataFrame value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);

        writer.WriteStartObject();

        writer.WriteName(value.Name);

        writer.WritePropertyName(DataFramePropertyNames.Columns);

        writer.WriteStartArray();

        foreach (var column in value.GetReadOnlySeriesEnumerable())
        {
            SeriesJsonWriter.Write(writer, column, options);
        }

        writer.WriteEndArray();

        writer.WriteEndObject();
    }

    /// <summary>Writes a collection of frames as <c>{ "name": ..., "frames": [ DataFrame, ... ] }</c>.</summary>
    internal static void WriteCollection(
        Utf8JsonWriter writer, string? name, IEnumerable<IReadOnlyDataFrame> frames, JsonSerializerOptions options)
    {
        writer.WriteStartObject();

        writer.WriteName(name);

        writer.WritePropertyName(DataFramePropertyNames.Frames);

        writer.WriteStartArray();

        foreach (var frame in frames)
        {
            Write(writer, frame, options);
        }

        writer.WriteEndArray();

        writer.WriteEndObject();
    }
}
