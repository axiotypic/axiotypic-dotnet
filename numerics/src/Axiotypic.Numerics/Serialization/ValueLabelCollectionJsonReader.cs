// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics.Serialization;

internal static class ValueLabelCollectionJsonReader
{
    public static ValueLabelCollection? ReadLabels(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("Expected start of object");
        }

        string? dataType = null;
        var length = -1;
        ValueLabelCollection? labels = null;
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

            if (property == NumericsPropertyNames.Length)
            {
                if (length >= 0)
                {
                    throw new JsonException("Label length must be specified only once.");
                }

                length = SeriesValuesJsonReader.ReadLength(ref reader);
            }
            else if (property == NumericsPropertyNames.DataType)
            {
                if (dataType is not null)
                {
                    throw new JsonException("Label data type must be specified only once.");
                }

                dataType = SeriesValuesJsonReader.ReadDataType(ref reader);
            }
            else if (property == NumericsPropertyNames.Values)
            {
                if (seenValues || labels is not null)
                {
                    throw new JsonException("Label values must be specified only once.");
                }

                seenValues = true;

                if (length < 0 || dataType is null)
                {
                    throw new JsonException("Label data type and length must come before the values");
                }

                labels = GetCodec(dataType).ReadLabels(ref reader, length);
            }
            else
            {
                throw new JsonException($"Unexpected property: {property}");
            }
        }

        if (!completed)
        {
            throw new JsonException("Expected end of object");
        }

        if (labels is null)
        {
            if (length == 0 && dataType is not null)
            {
                return GetCodec(dataType).CreateEmptyLabels();
            }

            throw new JsonException("Label data type, length, and values must be specified");
        }

        return labels;
    }

    private static SeriesJsonCodec GetCodec(string dataType)
    {
        return Series.TryGetDataType(dataType, out var type)
            ? SeriesJsonCodec.Get(type)
            : throw new JsonException("Unknown label data type.");
    }

    internal static ValueLabelCollection<T> ReadLabels<T>(ref Utf8JsonReader reader, int length, JsonValueReader<T> valueReader)
        where T : IEquatable<T>
    {
        if (!SeriesValuesJsonReader.ReadSkippingComments(ref reader) || reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("Expected start of object for labels");
        }

        // Build the final indexes as we read. Avoid reserving the full unverified length.
        var labels = new ValueLabelCollection<T>(Math.Min(length, 4096));

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                if (labels.Count != length)
                {
                    throw new JsonException("Declared length does not match the number of labels");
                }

                return labels;
            }

            if (reader.TokenType == JsonTokenType.Comment)
            {
                continue;
            }

            if (reader.TokenType != JsonTokenType.PropertyName)
            {
                throw new JsonException("Expected label name");
            }

            var label = reader.GetText()!;

            if (!SeriesValuesJsonReader.ReadSkippingComments(ref reader))
            {
                throw new JsonException("Unexpected end of JSON while reading label value");
            }

            if (reader.TokenType is not (JsonTokenType.Number
                or JsonTokenType.String
                or JsonTokenType.True
                or JsonTokenType.False
                or JsonTokenType.Null))
            {
                throw new JsonException("Expected scalar label value");
            }

            if (labels.Count >= SeriesJsonConstants.MaximumSerializedLength || labels.Count >= length)
            {
                throw new JsonException("Label values exceed the allowed length");
            }

            T value;
            try
            {
                value = valueReader(ref reader);
            }
            catch (OverflowException exception)
            {
                throw new JsonException("Label value is outside the declared data type's range.", exception);
            }

            if (!labels.TryAdd(new(value, label)))
            {
                throw new JsonException("Label names and values must be unique.");
            }
        }

        throw new JsonException("Expected end of label values");
    }
}
