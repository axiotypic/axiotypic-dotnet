// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.DataFrames.Serialization;

internal static class SeriesJsonReader
{
    public static Series? Read(ref Utf8JsonReader reader)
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

        while (SeriesValuesJsonReader.TryReadPropertyName(ref reader, out var property))
        {
            if (property == DataFramePropertyNames.Name)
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
            else if (property == DataFramePropertyNames.Categories)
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
            else if (property == DataFramePropertyNames.Labels)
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
            else if (property == DataFramePropertyNames.Data)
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

        if (values is null)
        {
            throw new JsonException("Cannot read series without values");
        }

        return SeriesJsonCodec.Get(values.DataType).CreateSeries(values, name, categories, valueLabelCollection);
    }
}
