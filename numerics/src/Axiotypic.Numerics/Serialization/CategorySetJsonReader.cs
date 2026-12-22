// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// JSON deserialization helpers for <see cref="ICategorySet"/> /
/// <see cref="CategorySet{T}"/>. Reads the data-type tag from the JSON object
/// and dispatches to the appropriate strongly-typed reader.
/// </summary>
public static class CategorySetJsonReader
{
    /// <summary>Reads a category set from <paramref name="reader"/>; throws <see cref="JsonException"/> when values are missing or invalid.</summary>
    public static ICategorySet? Read(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("Expected start of object");
        }

        string? dataType = null;
        var length = -1;
        SeriesJsonCodec? codec = null;
        Series? values = null;
        var ordered = false;
        var seenDataType = false;
        var seenLength = false;
        var seenValues = false;
        var seenOrdered = false;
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

            if (property == NumericsPropertyNames.DataType)
            {
                if (seenDataType)
                {
                    throw new JsonException("Category set data type must be specified only once.");
                }

                seenDataType = true;

                dataType = SeriesValuesJsonReader.ReadDataType(ref reader);
            }
            else if (property == NumericsPropertyNames.Length)
            {
                if (seenLength)
                {
                    throw new JsonException("Category set length must be specified only once.");
                }

                seenLength = true;

                length = SeriesValuesJsonReader.ReadLength(ref reader);

                if (values is not null && values.Length != length)
                {
                    throw new JsonException("Declared length does not match the number of category set values");
                }
            }
            else if (property == NumericsPropertyNames.Ordered)
            {
                if (seenOrdered)
                {
                    throw new JsonException("Whether a category set is ordered must be specified only once.");
                }

                seenOrdered = true;

                if (!SeriesValuesJsonReader.ReadSkippingComments(ref reader)
                    || reader.TokenType is not (JsonTokenType.True or JsonTokenType.False))
                {
                    throw new JsonException("Whether a category set is ordered must be true or false");
                }

                ordered = reader.GetBoolean();
            }
            else if (property == NumericsPropertyNames.Values)
            {
                if (seenValues)
                {
                    throw new JsonException("Category set values must be specified only once.");
                }

                seenValues = true;

                if (dataType is null)
                {
                    throw new JsonException("Cannot read category set without data type");
                }

                codec = SeriesJsonCodec.Get(dataType);

                if (!SeriesValuesJsonReader.ReadSkippingComments(ref reader) || reader.TokenType != JsonTokenType.StartArray)
                {
                    throw new JsonException("Expected start of array");
                }

                values = codec.ReadValues(ref reader, length, SeriesJsonFormat.Default);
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

        if (codec is null || values is null)
        {
            throw new JsonException("Cannot read category set");
        }

        if (length > -1 && values.Length != length)
        {
            throw new JsonException("Declared length does not match the number of category set values");
        }

        // The order flag may follow the values, so the set is built last.
        return codec.CreateCategorySet(values, ordered);
    }

    /// <summary>Reads a strongly-typed category set of <typeparamref name="T"/> from <paramref name="reader"/>.</summary>
    public static CategorySet<T>? Read<T>(ref Utf8JsonReader reader)
        where T : IEquatable<T>
    {
        var result = Read(ref reader);

        if (result is not null and not CategorySet<T>)
        {
            throw new JsonException($"Deserialized category set of type '{result.GetType()}' cannot be assigned to '{typeof(CategorySet<T>)}'.");
        }

        return (CategorySet<T>?)result;
    }
}
