// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// A <see cref="JsonConverter{T}"/> that reads and writes a <see cref="SeriesValue"/> with its type, as in
/// <c>{"d":"int32","v":5}</c>. The type tag comes first. The tag and the value are written as in a series.
/// </summary>
/// <remarks>
/// JSON does not carry 128-bit integers. Writing one throws <see cref="NotSupportedException"/>. Writing a null string
/// throws <see cref="JsonException"/>, because a missing string is an NA <see cref="NaValue{T}"/>.
/// </remarks>
public sealed class SeriesValueJsonConverter : JsonConverter<SeriesValue>
{
    /// <inheritdoc/>
    public override SeriesValue Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("Expected start of object");
        }

        SeriesJsonCodec? codec = null;
        SeriesValue? value = null;

        while (SeriesValuesJsonReader.ReadSkippingComments(ref reader))
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                return value ?? throw new JsonException("Data type and value must be specified");
            }

            if (reader.TokenType != JsonTokenType.PropertyName)
            {
                throw new JsonException("Expected property name");
            }

            var property = reader.GetSchemaName();

            if (property == NumericsPropertyNames.DataType)
            {
                if (codec is not null)
                {
                    throw new JsonException("Data type must be specified only once.");
                }

                codec = SeriesJsonCodec.Get(SeriesValuesJsonReader.ReadDataType(ref reader));
            }
            else if (property == NumericsPropertyNames.Values)
            {
                if (value is not null)
                {
                    throw new JsonException("Value must be specified only once.");
                }

                if (codec is null)
                {
                    throw new JsonException("Cannot read a value without data type");
                }

                if (!SeriesValuesJsonReader.ReadSkippingComments(ref reader))
                {
                    break;
                }

                value = codec.ReadValue(ref reader);
            }
            else
            {
                throw new JsonException($"Unexpected property name: {property}");
            }
        }

        throw new JsonException("Expected end of object");
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, SeriesValue value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        JsonExceptionHelper.ThrowIfWideInteger(value.DataType);

        writer.WriteStartObject();
        writer.WriteString(NumericsPropertyNames.DataType, Series.GetDataTypeLabel(value.DataType));
        writer.WritePropertyName(NumericsPropertyNames.Values);
        SeriesJsonCodec.Get(value.DataType).WriteValue(writer, value, options);
        writer.WriteEndObject();
    }
}
