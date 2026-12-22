// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics.Serialization;

internal static class SeriesJsonReader
{
    public static Series? Read(ref Utf8JsonReader reader, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("Expected start of object");
        }

        string? name = null;
        ICategorySet? categories = null;
        ValueLabelCollection? valueLabelCollection = null;
        Series? values = null;
        var seenName = false;
        var seenCategories = false;
        var seenLabels = false;
        var seenValues = false;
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

            var property = reader.GetSchemaName();

            if (property == NumericsPropertyNames.Name)
            {
                if (seenName)
                {
                    throw new JsonException("Series name must be specified only once.");
                }

                seenName = true;

                if (!SeriesValuesJsonReader.ReadSkippingComments(ref reader) || reader.TokenType is not (JsonTokenType.String or JsonTokenType.Null))
                {
                    throw new JsonException("Expected string or null for series name");
                }

                name = reader.GetText();
            }
            else if (property == NumericsPropertyNames.Categories)
            {
                if (seenCategories)
                {
                    throw new JsonException("Series categories must be specified only once.");
                }

                seenCategories = true;

                if (!SeriesValuesJsonReader.ReadSkippingComments(ref reader))
                {
                    throw new JsonException("Unexpected end of JSON");
                }

                categories = reader.TokenType == JsonTokenType.Null ? null : CategorySetJsonReader.Read(ref reader);
            }
            else if (property == NumericsPropertyNames.Labels)
            {
                if (seenLabels)
                {
                    throw new JsonException("Series labels must be specified only once.");
                }

                seenLabels = true;

                if (!SeriesValuesJsonReader.ReadSkippingComments(ref reader))
                {
                    throw new JsonException("Unexpected end of JSON");
                }

                valueLabelCollection = reader.TokenType == JsonTokenType.Null ? null : ValueLabelCollectionJsonReader.ReadLabels(ref reader);
            }
            else if (property == NumericsPropertyNames.Data)
            {
                if (seenValues)
                {
                    throw new JsonException("Series values must be specified only once.");
                }

                seenValues = true;

                if (!SeriesValuesJsonReader.ReadSkippingComments(ref reader))
                {
                    throw new JsonException("Unexpected end of JSON");
                }

                values = SeriesValuesJsonReader.ReadValues(ref reader, SeriesJsonFormat.Default);
            }
            else
            {
                throw new JsonException($"Unexpected property name: {property}");
            }
        }

        if (!completed)
        {
            throw new JsonException("Expected end of object");
        }

        if (values is null)
        {
            throw new JsonException("Cannot read series without values");
        }

        return SeriesJsonCodec.Get(values.DataType).CreateSeries(values, name, categories, valueLabelCollection);
    }
}
