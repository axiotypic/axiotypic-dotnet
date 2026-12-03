// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Collections.Generic;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// JSON converter for <see cref="ReadOnlyDataFrame"/>. Reads frames as
/// <c>{ "n": ..., "col": [ Series, Series, ... ] }</c> directly into a
/// <see cref="ReadOnlyDataFrame"/> and writes via <see cref="DataFrameJsonWriter"/>.
/// </summary>
public class ReadOnlyDataFrameJsonConverter : JsonConverter<ReadOnlyDataFrame>
{
    /// <summary>The default instance used by the source-generated JSON pipeline.</summary>
    public static readonly ReadOnlyDataFrameJsonConverter Default = new();

    /// <inheritdoc />
    public override bool CanConvert(Type typeToConvert)
    {
        Debug.Assert(typeToConvert is not null);
        return typeToConvert.IsAssignableTo(typeof(ReadOnlyDataFrame));
    }

    /// <inheritdoc />
    public override ReadOnlyDataFrame Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("Expected start of object");
        }

        string? name = null;
        ListCollection<ReadOnlySeries> columns = [];
        var seenName = false;
        var seenColumns = false;
        var completed = false;

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                completed = true;
                break;
            }

            if (reader.TokenType == JsonTokenType.Comment)
            {
                continue;
            }

            if (reader.TokenType != JsonTokenType.PropertyName)
            {
                throw new JsonException("Expected property name");
            }

            var propertyName = reader.GetString();

            if (propertyName == NumericsPropertyNames.Name)
            {
                if (seenName)
                {
                    throw new JsonException("Data frame name must be specified only once.");
                }

                seenName = true;

                if (!SeriesValuesJsonReader.ReadSkippingComments(ref reader) || reader.TokenType is not (JsonTokenType.String or JsonTokenType.Null))
                {
                    throw new JsonException("Expected string or null for data frame name");
                }

                name = reader.GetString();
            }
            else if (propertyName == NumericsPropertyNames.Columns)
            {
                if (seenColumns)
                {
                    throw new JsonException("Data frame columns must be specified only once.");
                }

                seenColumns = true;

                if (!SeriesValuesJsonReader.ReadSkippingComments(ref reader) || reader.TokenType != JsonTokenType.StartArray)
                {
                    throw new JsonException("Expected start of array");
                }

                var arrayCompleted = false;

                while (reader.Read())
                {
                    if (reader.TokenType == JsonTokenType.EndArray)
                    {
                        arrayCompleted = true;
                        break;
                    }

                    if (reader.TokenType == JsonTokenType.Comment)
                    {
                        continue;
                    }

                    var series = SeriesJsonReader.Read(ref reader, options)?.AsReadOnly();

                    if (series is null)
                    {
                        throw new JsonException("Expected series");
                    }

                    columns.Add(series);
                }

                if (!arrayCompleted)
                {
                    throw new JsonException("Expected end of array");
                }
            }
            else
            {
                throw new JsonException($"Unexpected property name: {propertyName}");
            }
        }

        if (!completed)
        {
            throw new JsonException("Expected end of object");
        }

        try
        {
            return new ReadOnlyDataFrame(columns.AsReadOnly(), name);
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
