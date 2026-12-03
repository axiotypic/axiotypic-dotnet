// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using Axiotypic.Collections.Memory;

namespace Axiotypic.Numerics.Serialization;

#pragma warning disable AXIOTYPIC001 // ArrayBuilder ref struct warning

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

            var property = reader.GetString();

            if (property == NumericsPropertyNames.Length)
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
            else if (property == NumericsPropertyNames.DataType)
            {
                if (dataType is not null)
                {
                    throw new JsonException("Label data type must be specified only once.");
                }

                if (!SeriesValuesJsonReader.ReadSkippingComments(ref reader) || reader.TokenType != JsonTokenType.String)
                {
                    throw new JsonException("Data type must be specified as a string");
                }

                dataType = reader.GetString();

                if (dataType is null)
                {
                    throw new JsonException("Data type must be specified");
                }
            }
            else if (property == NumericsPropertyNames.Values)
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
                    SeriesDataType.Float64 => ReadNumberLabels<double>(ref reader, length),
                    SeriesDataType.Float32 => ReadNumberLabels<float>(ref reader, length),
                    SeriesDataType.Float16 => ReadNumberLabels<Half>(ref reader, length),
                    SeriesDataType.Int64 => ReadNumberLabels<long>(ref reader, length),
                    SeriesDataType.UInt64 => ReadNumberLabels<ulong>(ref reader, length),
                    SeriesDataType.Int32 => ReadNumberLabels<int>(ref reader, length),
                    SeriesDataType.UInt32 => ReadNumberLabels<uint>(ref reader, length),
                    SeriesDataType.Int16 => ReadNumberLabels<short>(ref reader, length),
                    SeriesDataType.UInt16 => ReadNumberLabels<ushort>(ref reader, length),
                    SeriesDataType.Int8 => ReadNumberLabels<sbyte>(ref reader, length),
                    SeriesDataType.UInt8 => ReadNumberLabels<byte>(ref reader, length),
                    SeriesDataType.DateTime64 => ReadNumberLabels<DateTime64>(ref reader, length),
                    SeriesDataType.DateTime => ReadDateTimeLabels(ref reader, length),
                    SeriesDataType.DateTimeOffset => ReadDateTimeOffsetLabels(ref reader, length),
                    SeriesDataType.Bool => ReadBooleanLabels(ref reader, length),
                    SeriesDataType.Char => ReadCharLabels(ref reader, length),
                    SeriesDataType.String => ReadStringLabels(ref reader, length),
                    SeriesDataType.NaFloat64 => ReadNaNumberLabels<NaFloat<double>, double>(ref reader, length),
                    SeriesDataType.NaFloat32 => ReadNaNumberLabels<NaFloat<float>, float>(ref reader, length),
                    SeriesDataType.NaFloat16 => ReadNaNumberLabels<NaFloat<Half>, Half>(ref reader, length),
                    SeriesDataType.NaInt64 => ReadNaNumberLabels<NaInt<long>, long>(ref reader, length),
                    SeriesDataType.NaUInt64 => ReadNaNumberLabels<NaInt<ulong>, ulong>(ref reader, length),
                    SeriesDataType.NaInt32 => ReadNaNumberLabels<NaInt<int>, int>(ref reader, length),
                    SeriesDataType.NaUInt32 => ReadNaNumberLabels<NaInt<uint>, uint>(ref reader, length),
                    SeriesDataType.NaInt16 => ReadNaNumberLabels<NaInt<short>, short>(ref reader, length),
                    SeriesDataType.NaUInt16 => ReadNaNumberLabels<NaInt<ushort>, ushort>(ref reader, length),
                    SeriesDataType.NaInt8 => ReadNaNumberLabels<NaInt<sbyte>, sbyte>(ref reader, length),
                    SeriesDataType.NaUInt8 => ReadNaNumberLabels<NaInt<byte>, byte>(ref reader, length),
                    SeriesDataType.NaDateTime64 => ReadNaNumberLabels<NaInt<DateTime64>, DateTime64>(ref reader, length),
                    SeriesDataType.NaDateTime => ReadNaDateTimeLabels(ref reader, length),
                    SeriesDataType.NaDateTimeOffset => ReadNaDateTimeOffsetLabels(ref reader, length),
                    SeriesDataType.NaBool => ReadNaBooleanLabels(ref reader, length),
                    SeriesDataType.NaChar => ReadNaCharLabels(ref reader, length),
                    SeriesDataType.NaString => ReadNaStringLabels(ref reader, length),
                    _ => throw new JsonException($"Unsupported data type: {dataType}"),
                };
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

    private static ValueLabelCollection<T> ReadNumberLabels<T>(ref Utf8JsonReader reader, int length)
        where T : struct, INumber<T>
    {
        return ReadLabels(ref reader, length, (ref r) =>
        {
            if (r.TryGetNumber<T>(out var value))
            {
                return value;
            }

            if (SeriesValuesJsonReader.TryGetFloatingPointFromString<T>(ref r, out value))
            {
                return value;
            }

            throw new JsonException("Expected number value.");
        });
    }

    private static ValueLabelCollection<TSelf> ReadNaNumberLabels<TSelf, T>(ref Utf8JsonReader reader, int length)
        where T : struct, INumber<T>, IMinMaxValue<T>
        where TSelf : struct, INaNumber<TSelf, T>
    {
        return ReadLabels(ref reader, length, (ref r) =>
        {
            if (r.TokenType == JsonTokenType.Null)
            {
                return TSelf.Na;
            }

            if (r.TryGetNumber<T>(out var value))
            {
                try
                {
                    return TSelf.FromValue(value);
                }
                catch (ArgumentOutOfRangeException ex)
                {
                    throw new JsonException("Invalid label value.", ex);
                }
            }

            if (r.TokenType == JsonTokenType.String)
            {
                var str = r.GetString();
                if (str is not null
                    && (str.Equals(NaValue.NaValueLabel, StringComparison.OrdinalIgnoreCase)
                        || str.Equals(NaValue.NanValueLabel, StringComparison.OrdinalIgnoreCase)
                        || str.Equals(NaValue.NullValueLabel, StringComparison.OrdinalIgnoreCase)))
                {
                    return TSelf.Na;
                }
            }

            if (SeriesValuesJsonReader.TryGetFloatingPointFromString<T>(ref r, out value))
            {
                try
                {
                    return TSelf.FromValue(value);
                }
                catch (ArgumentOutOfRangeException ex)
                {
                    throw new JsonException("Invalid label value.", ex);
                }
            }

            throw new JsonException("Expected number value.");
        });
    }

    private static ValueLabelCollection<string> ReadStringLabels(ref Utf8JsonReader reader, int length)
    {
        return ReadLabels(ref reader, length, (ref r) =>
        {
            if (r.TokenType != JsonTokenType.String)
            {
                throw new JsonException("Expected non-null string value.");
            }

            return r.GetString() ?? throw new JsonException("Expected non-null string value.");
        });
    }

    private static ValueLabelCollection<NaValue<string>> ReadNaStringLabels(ref Utf8JsonReader reader, int length)
    {
        return ReadLabels(ref reader, length, (ref r) =>
        {
            if (r.TokenType == JsonTokenType.Null)
            {
                return NaValue<string>.Na;
            }

            if (r.TokenType != JsonTokenType.String)
            {
                throw new JsonException("Expected string or null value.");
            }

            return (NaValue<string>)r.GetString();
        });
    }

    private static ValueLabelCollection<char> ReadCharLabels(ref Utf8JsonReader reader, int length)
    {
        return ReadLabels(ref reader, length, (ref r) =>
        {
            if (r.TokenType != JsonTokenType.String)
            {
                throw new JsonException("Expected non-null string with single character.");
            }

            var s = r.GetString();
            if (s is null || s.Length != 1)
            {
                throw new JsonException("Expected non-null string with single character.");
            }

            return s[0];
        });
    }

    private static ValueLabelCollection<NaValue<char>> ReadNaCharLabels(ref Utf8JsonReader reader, int length)
    {
        return ReadLabels(ref reader, length, (ref r) =>
        {
            if (r.TokenType == JsonTokenType.Null)
            {
                return NaValue<char>.Na;
            }

            if (r.TokenType != JsonTokenType.String)
            {
                throw new JsonException("Expected non-null string with single character.");
            }

            var s = r.GetString();
            if (s is null)
            {
                return NaValue<char>.Na;
            }

            if (s.Length != 1)
            {
                throw new JsonException("Expected non-null string with single character.");
            }

            return (NaValue<char>)s[0];
        });
    }

    private static ValueLabelCollection<bool> ReadBooleanLabels(ref Utf8JsonReader reader, int length)
    {
        return ReadLabels(ref reader, length, (ref r) =>
        {
            if (r.TokenType == JsonTokenType.True)
            {
                return true;
            }

            if (r.TokenType == JsonTokenType.False)
            {
                return false;
            }

            throw new JsonException("Expected boolean value.");
        });
    }

    private static ValueLabelCollection<NaValue<bool>> ReadNaBooleanLabels(ref Utf8JsonReader reader, int length)
    {
        return ReadLabels(ref reader, length, (ref r) =>
        {
            if (r.TokenType == JsonTokenType.Null)
            {
                return NaValue<bool>.Na;
            }

            if (r.TokenType == JsonTokenType.True)
            {
                return (NaValue<bool>)true;
            }

            if (r.TokenType == JsonTokenType.False)
            {
                return (NaValue<bool>)false;
            }

            throw new JsonException("Expected boolean or null value.");
        });
    }

    private static ValueLabelCollection<DateTime> ReadDateTimeLabels(ref Utf8JsonReader reader, int length)
    {
        return ReadLabels(ref reader, length, (ref r) =>
        {
            if (r.TokenType != JsonTokenType.String || !r.TryGetDateTime(out var dt))
            {
                throw new JsonException("Expected valid DateTime string.");
            }

            return dt;
        });
    }

    private static ValueLabelCollection<NaValue<DateTime>> ReadNaDateTimeLabels(ref Utf8JsonReader reader, int length)
    {
        return ReadLabels(ref reader, length, (ref r) =>
        {
            if (r.TokenType == JsonTokenType.Null)
            {
                return NaValue<DateTime>.Na;
            }

            if (r.TokenType != JsonTokenType.String || !r.TryGetDateTime(out var dt))
            {
                throw new JsonException("Expected valid DateTime string or null.");
            }

            return (NaValue<DateTime>)dt;
        });
    }

    private static ValueLabelCollection<DateTimeOffset> ReadDateTimeOffsetLabels(ref Utf8JsonReader reader, int length)
    {
        return ReadLabels(ref reader, length, (ref r) =>
        {
            if (r.TokenType != JsonTokenType.String || !r.TryGetDateTimeOffset(out var dto))
            {
                throw new JsonException("Expected valid DateTimeOffset string.");
            }

            return dto;
        });
    }

    private static ValueLabelCollection<NaValue<DateTimeOffset>> ReadNaDateTimeOffsetLabels(ref Utf8JsonReader reader, int length)
    {
        return ReadLabels(ref reader, length, (ref r) =>
        {
            if (r.TokenType == JsonTokenType.Null)
            {
                return NaValue<DateTimeOffset>.Na;
            }

            if (r.TokenType != JsonTokenType.String || !r.TryGetDateTimeOffset(out var dto))
            {
                throw new JsonException("Expected valid DateTimeOffset string or null.");
            }

            return (NaValue<DateTimeOffset>)dto;
        });
    }

    private static ValueLabelCollection<T> ReadLabels<T>(ref Utf8JsonReader reader, int length, JsonValueReader<T> valueReader)
        where T : IEquatable<T>
    {
        if (!SeriesValuesJsonReader.ReadSkippingComments(ref reader) || reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("Expected start of object for labels");
        }

        const int MaxUnverifiedInitialCapacity = 4096;

        using var builder = length switch
        {
            > MaxUnverifiedInitialCapacity => new ArrayBuilder<ValueLabel<T>>(MaxUnverifiedInitialCapacity, rentFromPool: true),
            > -1 => new ArrayBuilder<ValueLabel<T>>(length, rentFromPool: false),
            _ => new ArrayBuilder<ValueLabel<T>>(rentFromPool: true),
        };
        var seenLabels = new HashSet<string>(StringComparer.Ordinal);
        var seenValues = new HashSet<T>();

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                if (builder.Count != length)
                {
                    throw new JsonException("Declared length does not match the number of labels");
                }

                return [.. builder.ToArray()];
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

            if (builder.Count >= SeriesJsonConstants.MaximumSerializedLength || builder.Count >= length)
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

            if (!seenLabels.Add(label) || !seenValues.Add(value))
            {
                throw new JsonException("Label names and values must be unique.");
            }

            builder.Add((value, label));
        }

        throw new JsonException("Expected end of label values");
    }
}
