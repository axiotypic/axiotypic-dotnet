// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Collections.Generic;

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
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("Expected start of object");
        }

        string? name = null;
        ListCollection<DataFrame> dataFrames = [];
        var seenName = false;
        var seenFrames = false;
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
                    throw new JsonException("Data set name must be specified only once.");
                }

                seenName = true;

                if (!SeriesValuesJsonReader.ReadSkippingComments(ref reader) || reader.TokenType is not (JsonTokenType.String or JsonTokenType.Null))
                {
                    throw new JsonException("Expected string or null for data set name");
                }

                name = reader.GetString();
            }
            else if (propertyName == NumericsPropertyNames.Frames)
            {
                if (seenFrames)
                {
                    throw new JsonException("Data set frames must be specified only once.");
                }

                seenFrames = true;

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

                    var dataFrame = DataFrameJsonConverter.Default.Read(ref reader, typeof(DataFrame), options);

                    if (dataFrame is null)
                    {
                        throw new JsonException("Expected data frame");
                    }

                    dataFrames.Add(dataFrame);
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
            return new DataFrameCollection(dataFrames, name);
        }
        catch (ArgumentException ex)
        {
            throw new JsonException("Invalid data set frames.", ex);
        }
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
