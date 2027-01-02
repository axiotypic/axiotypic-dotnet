// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>
/// JSON converter for <see cref="ReadOnlyDataFrame"/>. Reads frames as
/// <c>{ "name": ..., "col": [ Series, Series, ... ] }</c> directly into a
/// <see cref="ReadOnlyDataFrame"/> and writes via <see cref="DataFrameJsonWriter"/>.
/// </summary>
public class ReadOnlyDataFrameJsonConverter : JsonConverter<ReadOnlyDataFrame>
{
    /// <summary>The default instance used by the source-generated JSON pipeline.</summary>
    public static readonly ReadOnlyDataFrameJsonConverter Default = new();

    private static readonly ReadOnlySeriesJsonConverter s_seriesConverter = new();

    /// <inheritdoc />
    public override bool CanConvert(Type typeToConvert)
    {
        Debug.Assert(typeToConvert is not null);
        return typeToConvert.IsAssignableTo(typeof(ReadOnlyDataFrame));
    }

    /// <inheritdoc />
    public override ReadOnlyDataFrame Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var (name, columns) = DataFrameJsonReader.Read(
            ref reader, options, DataFramePropertyNames.Columns, s_seriesConverter);

        try
        {
            return new ReadOnlyDataFrame(columns.CreateSnapshot(), name);
        }
        catch (ArgumentException ex)
        {
            throw new JsonException("Invalid data frame columns.", ex);
        }
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, ReadOnlyDataFrame value, JsonSerializerOptions options)
    {
        DataFrameJsonWriter.Write(writer, value, options);
    }
}
