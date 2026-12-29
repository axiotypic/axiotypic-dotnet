// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Collections.Generic;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.DataFrames.Serialization;

// Frames and frame collections both contain an optional name and an array.
// Read each element in its target form so mutable column naming rules stay local to DataFrame.
internal static class DataFrameJsonReader
{
    internal static (string? Name, ListCollection<T> Items) Read<T>(
        ref Utf8JsonReader reader, JsonSerializerOptions options, string arrayProperty, JsonConverter<T> converter)
        where T : class
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("Expected start of object");
        }

        var isFrame = arrayProperty == DataFramePropertyNames.Columns;
        string? name = null;
        var seenName = false;
        var seenArray = false;
        ListCollection<T> items = [];

        while (SeriesValuesJsonReader.TryReadPropertyName(ref reader, out var property))
        {
            if (property == DataFramePropertyNames.Name)
            {
                if (seenName)
                {
                    throw new JsonException(isFrame
                        ? "Data frame name must be specified only once."
                        : "Data set name must be specified only once.");
                }

                seenName = true;
                if (!SeriesValuesJsonReader.ReadSkippingComments(ref reader)
                    || reader.TokenType is not (JsonTokenType.String or JsonTokenType.Null))
                {
                    throw new JsonException(isFrame
                        ? "Expected string or null for data frame name"
                        : "Expected string or null for data set name");
                }

                name = reader.GetText();
                continue;
            }

            if (property != arrayProperty)
            {
                throw new JsonException($"Unexpected property name: {property}");
            }

            if (seenArray)
            {
                throw new JsonException(isFrame
                    ? "Data frame columns must be specified only once."
                    : "Data set frames must be specified only once.");
            }

            seenArray = true;
            if (!SeriesValuesJsonReader.ReadSkippingComments(ref reader) || reader.TokenType != JsonTokenType.StartArray)
            {
                throw new JsonException("Expected start of array");
            }

            while (true)
            {
                if (!SeriesValuesJsonReader.ReadSkippingComments(ref reader))
                {
                    throw new JsonException("Expected end of array");
                }

                if (reader.TokenType == JsonTokenType.EndArray)
                {
                    break;
                }

                items.Add(converter.Read(ref reader, typeof(T), options)
                    ?? throw new JsonException(isFrame ? "Expected series" : "Expected data frame"));
            }
        }

        return (name, items);
    }
}
