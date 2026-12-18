// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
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
        PendingCategorySet? categorySet = null;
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

            if (reader.ValueTextEquals(NumericsPropertyNames.DataType))
            {
                if (seenDataType)
                {
                    throw new JsonException("Category set data type must be specified only once.");
                }

                seenDataType = true;

                if (!SeriesValuesJsonReader.ReadSkippingComments(ref reader) || reader.TokenType != JsonTokenType.String)
                {
                    throw new JsonException("Data type must be specified as a string");
                }

                dataType = reader.GetSchemaName();
            }
            else if (reader.ValueTextEquals(NumericsPropertyNames.Length))
            {
                if (seenLength)
                {
                    throw new JsonException("Category set length must be specified only once.");
                }

                seenLength = true;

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
                    throw new JsonException("Length must be less than or equal to "
                        + SeriesJsonConstants.MaximumSerializedLength);
                }

                if (categorySet is not null && categorySet.Count != length)
                {
                    throw new JsonException("Declared length does not match the number of category set values");
                }
            }
            else if (reader.ValueTextEquals(NumericsPropertyNames.Ordered))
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
            else if (reader.ValueTextEquals(NumericsPropertyNames.Values))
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

                if (!Series.TryGetDataType(dataType, out var dtype))
                {
                    throw new JsonException($"Unsupported data type: {dataType}");
                }

                if (!SeriesValuesJsonReader.ReadSkippingComments(ref reader) || reader.TokenType != JsonTokenType.StartArray)
                {
                    throw new JsonException("Expected start of array");
                }

                categorySet = dtype switch
                {
                    SeriesDataType.Int64 => CreateCategorySet(SeriesValuesJsonReader.ReadNumberValues<long>(ref reader, length)),
                    SeriesDataType.UInt64 => CreateCategorySet(SeriesValuesJsonReader.ReadNumberValues<ulong>(ref reader, length)),
                    SeriesDataType.Int32 => CreateCategorySet(SeriesValuesJsonReader.ReadNumberValues<int>(ref reader, length)),
                    SeriesDataType.UInt32 => CreateCategorySet(SeriesValuesJsonReader.ReadNumberValues<uint>(ref reader, length)),
                    SeriesDataType.Int16 => CreateCategorySet(SeriesValuesJsonReader.ReadNumberValues<short>(ref reader, length)),
                    SeriesDataType.UInt16 => CreateCategorySet(SeriesValuesJsonReader.ReadNumberValues<ushort>(ref reader, length)),
                    SeriesDataType.Int8 => CreateCategorySet(SeriesValuesJsonReader.ReadNumberValues<sbyte>(ref reader, length)),
                    SeriesDataType.UInt8 => CreateCategorySet(SeriesValuesJsonReader.ReadNumberValues<byte>(ref reader, length)),
                    SeriesDataType.Float64 => CreateCategorySet(SeriesValuesJsonReader.ReadNumberValues<double>(ref reader, length)),
                    SeriesDataType.Float32 => CreateCategorySet(SeriesValuesJsonReader.ReadNumberValues<float>(ref reader, length)),
                    SeriesDataType.Float16 => CreateCategorySet(SeriesValuesJsonReader.ReadNumberValues<Half>(ref reader, length)),
                    SeriesDataType.DateTime64 => CreateCategorySet(SeriesValuesJsonReader.ReadNumberValues<DateTime64>(ref reader, length)),
                    SeriesDataType.DateTime => CreateCategorySet(SeriesValuesJsonReader.ReadDateTimeValues(ref reader, length)),
                    SeriesDataType.DateTimeOffset => CreateCategorySet(SeriesValuesJsonReader.ReadDateTimeOffsetValues(ref reader, length)),
                    SeriesDataType.Bool => CreateCategorySet(SeriesValuesJsonReader.ReadBooleanValues(ref reader, length)),
                    SeriesDataType.Char => CreateCategorySet(SeriesValuesJsonReader.ReadCharValues(ref reader, length)),
                    SeriesDataType.String => CreateCategorySet(SeriesValuesJsonReader.ReadStringValues(ref reader, length)),
                    SeriesDataType.NaFloat64 => CreateCategorySet(SeriesValuesJsonReader.ReadNaNumberValues<NaFloat<double>, double>(ref reader, length)),
                    SeriesDataType.NaFloat32 => CreateCategorySet(SeriesValuesJsonReader.ReadNaNumberValues<NaFloat<float>, float>(ref reader, length)),
                    SeriesDataType.NaFloat16 => CreateCategorySet(SeriesValuesJsonReader.ReadNaNumberValues<NaFloat<Half>, Half>(ref reader, length)),
                    SeriesDataType.NaInt64 => CreateCategorySet(SeriesValuesJsonReader.ReadNaNumberValues<NaInt<long>, long>(ref reader, length)),
                    SeriesDataType.NaUInt64 => CreateCategorySet(SeriesValuesJsonReader.ReadNaNumberValues<NaInt<ulong>, ulong>(ref reader, length)),
                    SeriesDataType.NaInt32 => CreateCategorySet(SeriesValuesJsonReader.ReadNaNumberValues<NaInt<int>, int>(ref reader, length)),
                    SeriesDataType.NaUInt32 => CreateCategorySet(SeriesValuesJsonReader.ReadNaNumberValues<NaInt<uint>, uint>(ref reader, length)),
                    SeriesDataType.NaInt16 => CreateCategorySet(SeriesValuesJsonReader.ReadNaNumberValues<NaInt<short>, short>(ref reader, length)),
                    SeriesDataType.NaUInt16 => CreateCategorySet(SeriesValuesJsonReader.ReadNaNumberValues<NaInt<ushort>, ushort>(ref reader, length)),
                    SeriesDataType.NaInt8 => CreateCategorySet(SeriesValuesJsonReader.ReadNaNumberValues<NaInt<sbyte>, sbyte>(ref reader, length)),
                    SeriesDataType.NaUInt8 => CreateCategorySet(SeriesValuesJsonReader.ReadNaNumberValues<NaInt<byte>, byte>(ref reader, length)),
                    SeriesDataType.NaDateTime64 => CreateCategorySet(SeriesValuesJsonReader.ReadNaNumberValues<NaInt<DateTime64>, DateTime64>(ref reader, length)),
                    SeriesDataType.NaDateTime => CreateCategorySet(SeriesValuesJsonReader.ReadNaDateTimeValues(ref reader, length)),
                    SeriesDataType.NaDateTimeOffset => CreateCategorySet(SeriesValuesJsonReader.ReadNaDateTimeOffsetValues(ref reader, length)),
                    SeriesDataType.NaBool => CreateCategorySet(SeriesValuesJsonReader.ReadNaBooleanValues(ref reader, length)),
                    SeriesDataType.NaChar => CreateCategorySet(SeriesValuesJsonReader.ReadNaCharValues(ref reader, length)),
                    SeriesDataType.NaString => CreateCategorySet(SeriesValuesJsonReader.ReadNaStringValues(ref reader, length)),
                    _ => throw new JsonException($"Unsupported data type: {dtype}")
                };
            }
            else
            {
                throw new JsonException($"Unexpected property name: {reader.GetSchemaName()}");
            }
        }

        if (!completed)
        {
            throw new JsonException("Expected end of object");
        }

        if (categorySet is null)
        {
            throw new JsonException("Cannot read category set");
        }

        if (length > -1 && categorySet.Count != length)
        {
            throw new JsonException("Declared length does not match the number of category set values");
        }

        return categorySet.Create(ordered);
    }

    private static PendingCategorySet<T> CreateCategorySet<T>(Series<T> values)
        where T : IEquatable<T>
    {
        return new PendingCategorySet<T>(values);
    }

    // The order flag may follow the values. Wait for it before building either kind of set.
    private abstract class PendingCategorySet(int count)
    {
        public int Count { get; } = count;

        public abstract ICategorySet Create(bool ordered);
    }

    private sealed class PendingCategorySet<T>(Series<T> values) : PendingCategorySet(values.Length)
        where T : IEquatable<T>
    {
        public override ICategorySet Create(bool ordered)
        {
            // Reserve only for the values actually read, never for an unverified length.
            var set = new CategorySet<T>(values.Length, ordered);

            foreach (var value in values.AsReadOnlySpan())
            {
                if (ordered && MissingValue<T>.Is(value))
                {
                    throw new JsonException("An ordered category set cannot list a missing value.");
                }

                if (!set.Add(value))
                {
                    throw new JsonException("Category set values must be unique.");
                }
            }

            return set;
        }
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
