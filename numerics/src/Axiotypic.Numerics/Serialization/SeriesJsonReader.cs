// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;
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

            var propertyName = reader.GetString();

            if (propertyName == NumericsPropertyNames.Name)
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

                name = reader.GetString();
            }
            else if (propertyName == NumericsPropertyNames.Categories)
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
            else if (propertyName == NumericsPropertyNames.Labels)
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
            else if (propertyName == NumericsPropertyNames.Data)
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
                throw new JsonException($"Unexpected property name: {propertyName}");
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

        return CreateSeries(name, values, categories, valueLabelCollection);
    }

    private static Series CreateSeries(
        string? name,
        Series data,
        ICategorySet? categorySet,
        ValueLabelCollection? valueLabelCollection)
    {
        ArgumentNullException.ThrowIfNull(data);

        return data.DataType switch
        {
            SeriesDataType.Float64 => CreateSeries<double>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.Float32 => CreateSeries<float>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.Float16 => CreateSeries<Half>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.Int64 => CreateSeries<long>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.UInt64 => CreateSeries<ulong>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.Int32 => CreateSeries<int>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.UInt32 => CreateSeries<uint>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.Int16 => CreateSeries<short>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.UInt16 => CreateSeries<ushort>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.Int8 => CreateSeries<sbyte>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.UInt8 => CreateSeries<byte>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.DateTime64 => CreateSeries<DateTime64>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.DateTime => CreateSeries<DateTime>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.DateTimeOffset => CreateSeries<DateTimeOffset>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.Bool => CreateSeries<bool>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.Char => CreateSeries<char>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.String => CreateSeries<string>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.NaFloat64 => CreateNaFloatSeries<double>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.NaFloat32 => CreateNaFloatSeries<float>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.NaFloat16 => CreateNaFloatSeries<Half>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.NaInt64 => CreateNaIntSeries<long>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.NaUInt64 => CreateNaIntSeries<ulong>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.NaInt32 => CreateNaIntSeries<int>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.NaUInt32 => CreateNaIntSeries<uint>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.NaInt16 => CreateNaIntSeries<short>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.NaUInt16 => CreateNaIntSeries<ushort>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.NaInt8 => CreateNaIntSeries<sbyte>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.NaUInt8 => CreateNaIntSeries<byte>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.NaDateTime64 => CreateNaIntSeries<DateTime64>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.NaDateTime => CreateNaValueSeries<DateTime>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.NaDateTimeOffset => CreateNaValueSeries<DateTimeOffset>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.NaBool => CreateNaValueSeries<bool>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.NaChar => CreateNaValueSeries<char>(data, name, categorySet, valueLabelCollection),
            SeriesDataType.NaString => CreateNaValueSeries<string>(data, name, categorySet, valueLabelCollection),
            _ => throw new JsonException("Unsupported data type: " + data.DataType),
        };

        static Series<T> CreateSeries<T>(Series data, string? name, ICategorySet? categorySet, ValueLabelCollection? valueLabelCollection)
            where T : IEquatable<T>
        {
            if (categorySet is not null and not CategorySet<T>)
            {
                throw new JsonException($"Category set type '{categorySet.GetType()}' does not match series data type '{typeof(T)}'.");
            }

            if (valueLabelCollection is not null and not ValueLabelCollection<T>)
            {
                throw new JsonException($"Value label collection type '{valueLabelCollection.GetType()}' does not match series data type '{typeof(T)}'.");
            }

            try
            {
                return new Series<T>(((Series<T>)data).AsMemory(), name, (CategorySet<T>?)categorySet, (ValueLabelCollection<T>?)valueLabelCollection);
            }
            catch (ArgumentException ex)
            {
                throw new JsonException("Failed to create series from deserialized components.", ex);
            }
        }

        static Series<NaInt<T>> CreateNaIntSeries<T>(Series data, string? name, ICategorySet? categorySet, ValueLabelCollection? valueLabelCollection)
            where T : struct, IBinaryInteger<T>, IMinMaxValue<T>, IEquatable<T>
        {
            return CreateSeries<NaInt<T>>(data, name, categorySet, valueLabelCollection);
        }

        static Series<NaFloat<T>> CreateNaFloatSeries<T>(Series data, string? name, ICategorySet? categorySet, ValueLabelCollection? valueLabelCollection)
            where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>, IEquatable<T>
        {
            return CreateSeries<NaFloat<T>>(data, name, categorySet, valueLabelCollection);
        }

        static Series<NaValue<T>> CreateNaValueSeries<T>(Series data, string? name, ICategorySet? categorySet, ValueLabelCollection? valueLabelCollection)
            where T : IEquatable<T>, IComparable<T>, ISpanParsable<T>
        {
            return CreateSeries<NaValue<T>>(data, name, categorySet, valueLabelCollection);
        }
    }
}
