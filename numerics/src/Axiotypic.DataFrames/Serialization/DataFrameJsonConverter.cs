// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>
/// JSON converter for <see cref="DataFrame"/>. Reads frames as
/// <c>{ "name": ..., "col": [ Series, Series, ... ] }</c> using
/// <see cref="SeriesJsonConverter"/> for each column. Writes via
/// <see cref="DataFrameJsonWriter"/>.
/// </summary>
public class DataFrameJsonConverter : JsonConverter<DataFrame>
{
    /// <summary>The default instance used by the source-generated JSON pipeline.</summary>
    public static readonly DataFrameJsonConverter Default = new();

    /// <inheritdoc />
    public override bool CanConvert(Type typeToConvert)
    {
        Debug.Assert(typeToConvert is not null);
        return typeToConvert.IsAssignableTo(typeof(DataFrame));
    }

    /// <inheritdoc />
    public override DataFrame Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var (name, columns) = DataFrameJsonReader.Read(
            ref reader, options, DataFramePropertyNames.Columns, SeriesJsonConverter.Default);

        try
        {
            return new DataFrame(columns, name);
        }
        catch (ArgumentException ex)
        {
            throw new JsonException("Invalid data frame columns.", ex);
        }
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, DataFrame value, JsonSerializerOptions options)
    {
        DataFrameJsonWriter.Write(writer, value, options);
    }
}
