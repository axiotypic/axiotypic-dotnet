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

            if (reader.ValueTextEquals(NumericsPropertyNames.Length))
            {
                if (length >= 0)
                {
                    throw new JsonException("Label length must be specified only once.");
                }

                if (!SeriesValuesJsonReader.ReadSkippingComments(ref reader) || reader.TokenType != JsonTokenType.Number || !reader.TryGetInt32(out length))
                {
                    throw new JsonException("Length must be a valid 32-bit integer");
                }

                if (length < 0)
                {
                    throw new JsonException("Length must be greater than or equal to zero");
                }

                if (length > SeriesJsonConstants.MaximumSerializedLength)
                {
                    throw new JsonException("Length must be less than or equal to " + SeriesJsonConstants.MaximumSerializedLength);
                }
            }
            else if (reader.ValueTextEquals(NumericsPropertyNames.DataType))
            {
                if (dataType is not null)
                {
                    throw new JsonException("Label data type must be specified only once.");
                }

                if (!SeriesValuesJsonReader.ReadSkippingComments(ref reader) || reader.TokenType != JsonTokenType.String)
                {
                    throw new JsonException("Data type must be specified as a string");
                }

                dataType = reader.GetSchemaName();
            }
            else if (reader.ValueTextEquals(NumericsPropertyNames.Values))
            {
                if (seenValues || labels is not null)
                {
                    throw new JsonException("Label values must be specified only once.");
                }

                seenValues = true;

                if (length < 0)
                {
                    throw new JsonException();
                }

                if (dataType is null)
                {
                    throw new JsonException();
                }

                var type = GetLabelDataType(dataType);

                labels = type switch
                {
                    SeriesDataType.Float64 => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNumber<double>),
                    SeriesDataType.Float32 => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNumber<float>),
                    SeriesDataType.Float16 => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNumber<Half>),
                    SeriesDataType.Int64 => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNumber<long>),
                    SeriesDataType.UInt64 => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNumber<ulong>),
                    SeriesDataType.Int32 => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNumber<int>),
                    SeriesDataType.UInt32 => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNumber<uint>),
                    SeriesDataType.Int16 => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNumber<short>),
                    SeriesDataType.UInt16 => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNumber<ushort>),
                    SeriesDataType.Int8 => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNumber<sbyte>),
                    SeriesDataType.UInt8 => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNumber<byte>),
                    SeriesDataType.DateTime64 => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNumber<DateTime64>),
                    SeriesDataType.DateTime => ReadLabels(ref reader, length, SeriesJsonScalar.ReadDateTime),
                    SeriesDataType.DateTimeOffset => ReadLabels(ref reader, length, SeriesJsonScalar.ReadDateTimeOffset),
                    SeriesDataType.Bool => ReadLabels(ref reader, length, SeriesJsonScalar.ReadBoolean),
                    SeriesDataType.Char => ReadLabels(ref reader, length, SeriesJsonScalar.ReadChar),
                    SeriesDataType.String => ReadLabels(ref reader, length, SeriesJsonScalar.ReadString),
                    SeriesDataType.NaFloat64 => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNaNumberLabel<NaFloat<double>, double>),
                    SeriesDataType.NaFloat32 => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNaNumberLabel<NaFloat<float>, float>),
                    SeriesDataType.NaFloat16 => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNaNumberLabel<NaFloat<Half>, Half>),
                    SeriesDataType.NaInt64 => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNaNumberLabel<NaInt<long>, long>),
                    SeriesDataType.NaUInt64 => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNaNumberLabel<NaInt<ulong>, ulong>),
                    SeriesDataType.NaInt32 => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNaNumberLabel<NaInt<int>, int>),
                    SeriesDataType.NaUInt32 => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNaNumberLabel<NaInt<uint>, uint>),
                    SeriesDataType.NaInt16 => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNaNumberLabel<NaInt<short>, short>),
                    SeriesDataType.NaUInt16 => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNaNumberLabel<NaInt<ushort>, ushort>),
                    SeriesDataType.NaInt8 => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNaNumberLabel<NaInt<sbyte>, sbyte>),
                    SeriesDataType.NaUInt8 => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNaNumberLabel<NaInt<byte>, byte>),
                    SeriesDataType.NaDateTime64 => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNaNumberLabel<NaInt<DateTime64>, DateTime64>),
                    SeriesDataType.NaDateTime => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNaDateTime),
                    SeriesDataType.NaDateTimeOffset => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNaDateTimeOffset),
                    SeriesDataType.NaBool => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNaBoolean),
                    SeriesDataType.NaChar => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNaChar),
                    SeriesDataType.NaString => ReadLabels(ref reader, length, SeriesJsonScalar.ReadNaString),
                    _ => throw new JsonException($"Unsupported data type: {dataType}"),
                };
            }
            else
            {
                throw new JsonException($"Unexpected property: {reader.GetSchemaName()}");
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
                return CreateEmptyLabels(GetLabelDataType(dataType));
            }

            throw new JsonException("Label data type, length, and values must be specified");
        }

        return labels;
    }

    private static SeriesDataType GetLabelDataType(string dataType)
    {
        if (!Series.TryGetDataType(dataType, out var type))
        {
            throw new JsonException("Unknown label data type.");
        }

        return type;
    }

    private static ValueLabelCollection CreateEmptyLabels(SeriesDataType type)
    {
        return type switch
        {
            SeriesDataType.Float64 => new ValueLabelCollection<double>(),
            SeriesDataType.Float32 => new ValueLabelCollection<float>(),
            SeriesDataType.Float16 => new ValueLabelCollection<Half>(),
            SeriesDataType.Int64 => new ValueLabelCollection<long>(),
            SeriesDataType.UInt64 => new ValueLabelCollection<ulong>(),
            SeriesDataType.Int32 => new ValueLabelCollection<int>(),
            SeriesDataType.UInt32 => new ValueLabelCollection<uint>(),
            SeriesDataType.Int16 => new ValueLabelCollection<short>(),
            SeriesDataType.UInt16 => new ValueLabelCollection<ushort>(),
            SeriesDataType.Int8 => new ValueLabelCollection<sbyte>(),
            SeriesDataType.UInt8 => new ValueLabelCollection<byte>(),
            SeriesDataType.DateTime64 => new ValueLabelCollection<DateTime64>(),
            SeriesDataType.DateTime => new ValueLabelCollection<DateTime>(),
            SeriesDataType.DateTimeOffset => new ValueLabelCollection<DateTimeOffset>(),
            SeriesDataType.Bool => new ValueLabelCollection<bool>(),
            SeriesDataType.Char => new ValueLabelCollection<char>(),
            SeriesDataType.String => new ValueLabelCollection<string>(),
            SeriesDataType.NaFloat64 => new ValueLabelCollection<NaFloat<double>>(),
            SeriesDataType.NaFloat32 => new ValueLabelCollection<NaFloat<float>>(),
            SeriesDataType.NaFloat16 => new ValueLabelCollection<NaFloat<Half>>(),
            SeriesDataType.NaInt64 => new ValueLabelCollection<NaInt<long>>(),
            SeriesDataType.NaUInt64 => new ValueLabelCollection<NaInt<ulong>>(),
            SeriesDataType.NaInt32 => new ValueLabelCollection<NaInt<int>>(),
            SeriesDataType.NaUInt32 => new ValueLabelCollection<NaInt<uint>>(),
            SeriesDataType.NaInt16 => new ValueLabelCollection<NaInt<short>>(),
            SeriesDataType.NaUInt16 => new ValueLabelCollection<NaInt<ushort>>(),
            SeriesDataType.NaInt8 => new ValueLabelCollection<NaInt<sbyte>>(),
            SeriesDataType.NaUInt8 => new ValueLabelCollection<NaInt<byte>>(),
            SeriesDataType.NaDateTime64 => new ValueLabelCollection<NaInt<DateTime64>>(),
            SeriesDataType.NaDateTime => new ValueLabelCollection<NaValue<DateTime>>(),
            SeriesDataType.NaDateTimeOffset => new ValueLabelCollection<NaValue<DateTimeOffset>>(),
            SeriesDataType.NaBool => new ValueLabelCollection<NaValue<bool>>(),
            SeriesDataType.NaChar => new ValueLabelCollection<NaValue<char>>(),
            SeriesDataType.NaString => new ValueLabelCollection<NaValue<string>>(),
            _ => throw new JsonException($"Unsupported data type: {type}"),
        };
    }

    private static ValueLabelCollection<T> ReadLabels<T>(ref Utf8JsonReader reader, int length, JsonValueReader<T> valueReader)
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

            var label = reader.GetString();

            if (label is null)
            {
                throw new JsonException("Label must be specified.");
            }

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
