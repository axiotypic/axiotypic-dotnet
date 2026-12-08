// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Axiotypic.Collections.Memory;

namespace Axiotypic.Numerics.Serialization;

#pragma warning disable AXIOTYPIC001 // ArrayBuilder ref struct warning

/// <summary>
/// JSON deserialization helpers for the values of a <see cref="Series"/> / <see cref="Series{T}"/>.
/// The top-level <see cref="ReadValues(ref Utf8JsonReader, SeriesJsonFormat)"/>
/// reads the data-type tag from the JSON object and dispatches to the
/// appropriate strongly-typed reader.
/// </summary>
/// <remarks>Declared and actual lengths are limited to 1,048,576 scalar values.</remarks>
public static class SeriesValuesJsonReader
{
    /// <summary>Reads a series from <paramref name="reader"/>, dispatching on the embedded data-type tag.</summary>
    public static Series? ReadValues(ref Utf8JsonReader reader, SeriesJsonFormat format)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("Expected start of object");
        }

        string? dataType = null;
        var length = -1;
        Series? series = null;
        var seenDataType = false;
        var seenLength = false;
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

            if (propertyName == NumericsPropertyNames.DataType)
            {
                if (seenDataType)
                {
                    throw new JsonException("Series data type must be specified only once.");
                }

                seenDataType = true;

                if (!ReadSkippingComments(ref reader) || reader.TokenType != JsonTokenType.String)
                {
                    throw new JsonException("Data type must be specified as a string");
                }

                dataType = reader.GetString();

                if (dataType is null)
                {
                    throw new JsonException("Data type must be specified");
                }
            }
            else if (propertyName == NumericsPropertyNames.Length)
            {
                if (seenLength)
                {
                    throw new JsonException("Series length must be specified only once.");
                }

                seenLength = true;

                if (!ReadSkippingComments(ref reader) || reader.TokenType != JsonTokenType.Number || !reader.TryGetInt32(out length))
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

                if (series is not null && series.Length != length)
                {
                    throw new JsonException("Declared length does not match the number of values");
                }
            }
            else if (propertyName == NumericsPropertyNames.Values)
            {
                if (seenValues)
                {
                    throw new JsonException("Series values must be specified only once.");
                }

                seenValues = true;

                if (dataType is null)
                {
                    throw new JsonException("Cannot read series values without data type");
                }

                if (!Series.TryGetDataType(dataType, out var dtype))
                {
                    throw new JsonException($"Unsupported data type: {dataType}");
                }

                if (!ReadSkippingComments(ref reader) || reader.TokenType != JsonTokenType.StartArray)
                {
                    throw new JsonException("Expected start of array");
                }

                series = dtype switch
                {
                    SeriesDataType.Float64 => ReadNumberValues<double>(ref reader, length, format),
                    SeriesDataType.Float32 => ReadNumberValues<float>(ref reader, length, format),
                    SeriesDataType.Float16 => ReadNumberValues<Half>(ref reader, length, format),
                    SeriesDataType.Int64 => ReadNumberValues<long>(ref reader, length, format),
                    SeriesDataType.UInt64 => ReadNumberValues<ulong>(ref reader, length, format),
                    SeriesDataType.Int32 => ReadNumberValues<int>(ref reader, length, format),
                    SeriesDataType.UInt32 => ReadNumberValues<uint>(ref reader, length, format),
                    SeriesDataType.Int16 => ReadNumberValues<short>(ref reader, length, format),
                    SeriesDataType.UInt16 => ReadNumberValues<ushort>(ref reader, length, format),
                    SeriesDataType.Int8 => ReadNumberValues<sbyte>(ref reader, length, format),
                    SeriesDataType.UInt8 => ReadNumberValues<byte>(ref reader, length, format),
                    SeriesDataType.DateTime64 => ReadNumberValues<DateTime64>(ref reader, length, format),
                    SeriesDataType.DateTime => ReadDateTimeValues(ref reader, length, format),
                    SeriesDataType.DateTimeOffset => ReadDateTimeOffsetValues(ref reader, length, format),
                    SeriesDataType.Bool => ReadBooleanValues(ref reader, length),
                    SeriesDataType.Char => ReadCharValues(ref reader, length, format),
                    SeriesDataType.String => ReadStringValues(ref reader, length),
                    SeriesDataType.NaFloat64 => ReadNaNumberValues<NaFloat<double>, double>(ref reader, length, format),
                    SeriesDataType.NaFloat32 => ReadNaNumberValues<NaFloat<float>, float>(ref reader, length, format),
                    SeriesDataType.NaFloat16 => ReadNaNumberValues<NaFloat<Half>, Half>(ref reader, length, format),
                    SeriesDataType.NaInt64 => ReadNaNumberValues<NaInt<long>, long>(ref reader, length, format),
                    SeriesDataType.NaUInt64 => ReadNaNumberValues<NaInt<ulong>, ulong>(ref reader, length, format),
                    SeriesDataType.NaInt32 => ReadNaNumberValues<NaInt<int>, int>(ref reader, length, format),
                    SeriesDataType.NaUInt32 => ReadNaNumberValues<NaInt<uint>, uint>(ref reader, length, format),
                    SeriesDataType.NaInt16 => ReadNaNumberValues<NaInt<short>, short>(ref reader, length, format),
                    SeriesDataType.NaUInt16 => ReadNaNumberValues<NaInt<ushort>, ushort>(ref reader, length, format),
                    SeriesDataType.NaInt8 => ReadNaNumberValues<NaInt<sbyte>, sbyte>(ref reader, length, format),
                    SeriesDataType.NaUInt8 => ReadNaNumberValues<NaInt<byte>, byte>(ref reader, length, format),
                    SeriesDataType.NaDateTime64 => ReadNaNumberValues<NaInt<DateTime64>, DateTime64>(ref reader, length, format),
                    SeriesDataType.NaDateTime => ReadNaDateTimeValues(ref reader, length, format),
                    SeriesDataType.NaDateTimeOffset => ReadNaDateTimeOffsetValues(ref reader, length, format),
                    SeriesDataType.NaBool => ReadNaBooleanValues(ref reader, length, format),
                    SeriesDataType.NaChar => ReadNaCharValues(ref reader, length, format),
                    SeriesDataType.NaString => ReadNaStringValues(ref reader, length, format),
                    _ => throw new JsonException($"Unsupported data type: {dtype}")
                };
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

        if (series is null)
        {
            throw new JsonException("Series values must be specified");
        }

        return series;
    }

    internal static bool ReadSkippingComments(ref Utf8JsonReader reader)
    {
        while (reader.Read())
        {
            if (reader.TokenType != JsonTokenType.Comment)
            {
                return true;
            }
        }

        return false;
    }

    internal static Series<T> ReadValues<T>(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format,
        JsonValueReader<T> valueReader)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(valueReader);

        if (format != SeriesJsonFormat.Default)
        {
            throw new NotSupportedException($"Unsupported format: {format}");
        }

        if (reader.TokenType != JsonTokenType.StartArray)
        {
            throw new JsonException("Expected start of array");
        }

        if (length is < -1 or > SeriesJsonConstants.MaximumSerializedLength)
        {
            throw new JsonException("Invalid series length");
        }

        const int MaxUnverifiedInitialCapacity = 4096;

        using var builder = length switch
        {
            > MaxUnverifiedInitialCapacity => new ArrayBuilder<T>(MaxUnverifiedInitialCapacity, rentFromPool: true),
            > -1 => new ArrayBuilder<T>(length, rentFromPool: false),
            _ => new ArrayBuilder<T>(rentFromPool: true),
        };

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndArray)
            {
                if (length > -1 && builder.Count != length)
                {
                    throw new JsonException();
                }

                return Series.Create(builder.ToMemory());
            }

            if (reader.TokenType == JsonTokenType.Comment)
            {
                continue;
            }

            if (reader.TokenType is JsonTokenType.Number
                or JsonTokenType.String
                or JsonTokenType.True
                or JsonTokenType.False
                or JsonTokenType.Null)
            {
                if (builder.Count >= SeriesJsonConstants.MaximumSerializedLength
                    || (length >= 0 && builder.Count >= length))
                {
                    throw new JsonException("Series values exceed the allowed length");
                }

                builder.Add(valueReader(ref reader));
            }
            else
            {
                throw new JsonException("Expected scalar series value");
            }
        }

        throw new JsonException("Expected end of array");
    }

    /// <summary>Reads a non-NA numeric series of <typeparamref name="T"/> from <paramref name="reader"/>.</summary>
    public static Series<T> ReadNumberValues<T>(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
        where T : struct, INumber<T>
    {
        return ReadValues(ref reader, length, format, (ref r) =>
        {
            if (r.TryGetNumber<T>(out var num))
            {
                return num;
            }

            if (TryGetFloatingPointFromString<T>(ref r, out var value))
            {
                return value;
            }

            throw new JsonException("Expected number value");
        });
    }

    /// <summary>Reads an NA-aware numeric series of <typeparamref name="TSelf"/> over <typeparamref name="T"/> from <paramref name="reader"/>.</summary>
    public static Series<TSelf> ReadNaNumberValues<TSelf, T>(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
        where T : struct, INumber<T>, IMinMaxValue<T>
        where TSelf : struct, INaNumber<TSelf, T>
    {
        return ReadValues(ref reader, length, format, (ref r) =>
        {
            if (r.TokenType == JsonTokenType.Null)
            {
                return TSelf.Na;
            }

            if (r.TryGetNumber<T>(out var num))
            {
                try
                {
                    return TSelf.FromValue(num);
                }
                catch (ArgumentOutOfRangeException ex)
                {
                    throw new JsonException("Invalid series element value.", ex);
                }
            }

            if (TryGetFloatingPointFromString<T>(ref r, out var value))
            {
                try
                {
                    return TSelf.FromValue(value);
                }
                catch (ArgumentOutOfRangeException ex)
                {
                    throw new JsonException("Invalid series element value.", ex);
                }
            }

            if (r.TokenType == JsonTokenType.String)
            {
                var str = r.GetString();

                Debug.Assert(str is not null);

                if (str.Equals(NaValue.NaValueLabel, StringComparison.OrdinalIgnoreCase)
                    || str.Equals(NaValue.NanValueLabel, StringComparison.OrdinalIgnoreCase)
                    || str.Equals(NaValue.NullValueLabel, StringComparison.OrdinalIgnoreCase))
                {
                    return TSelf.Na;
                }

                throw new JsonException($"Invalid string value for number: {str}");
            }

            throw new JsonException("Expected number value");
        });
    }

    /// <summary>Reads a series of <see cref="string"/> from <paramref name="reader"/>.</summary>
    public static Series<string> ReadStringValues(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
    {
        return ReadValues(ref reader, length, format, (ref r) =>
        {
            if (r.TokenType != JsonTokenType.String)
            {
                throw new JsonException("Expected non-null string value.");
            }

            return r.GetString() ?? throw new JsonException("Expected non-null string value.");
        });
    }

    /// <summary>Reads an NA-aware series of <see cref="NaValue{T}"/> over <see cref="string"/> from <paramref name="reader"/>.</summary>
    public static Series<NaValue<string>> ReadNaStringValues(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
    {
        return ReadValues(ref reader, length, format, (ref r) =>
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

    /// <summary>Reads a series of <see cref="DateTime"/> from <paramref name="reader"/>.</summary>
    public static Series<DateTime> ReadDateTimeValues(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
    {
        return ReadValues(ref reader, length, format, (ref r) =>
        {
            if (r.TokenType != JsonTokenType.String || !r.TryGetDateTime(out var dt))
            {
                throw new JsonException("Expected valid DateTime string.");
            }

            return dt;
        });
    }

    /// <summary>Reads an NA-aware series of <see cref="NaValue{T}"/> over <see cref="DateTime"/> from <paramref name="reader"/>.</summary>
    public static Series<NaValue<DateTime>> ReadNaDateTimeValues(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
    {
        return ReadValues(ref reader, length, format, (ref r) =>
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

    /// <summary>Reads a series of <see cref="DateTimeOffset"/> from <paramref name="reader"/>.</summary>
    public static Series<DateTimeOffset> ReadDateTimeOffsetValues(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
    {
        return ReadValues(ref reader, length, format, (ref r) =>
        {
            if (r.TokenType != JsonTokenType.String || !r.TryGetDateTimeOffset(out var dto))
            {
                throw new JsonException("Expected valid DateTimeOffset string.");
            }

            return dto;
        });
    }

    /// <summary>Reads an NA-aware series of <see cref="NaValue{T}"/> over <see cref="DateTimeOffset"/>.</summary>
    public static Series<NaValue<DateTimeOffset>> ReadNaDateTimeOffsetValues(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
    {
        return ReadValues(ref reader, length, format, (ref r) =>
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

    /// <summary>Reads a series of <see cref="char"/> from <paramref name="reader"/>.</summary>
    public static Series<char> ReadCharValues(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
    {
        return ReadValues(ref reader, length, format, (ref r) =>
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

    /// <summary>Reads an NA-aware series of <see cref="NaValue{T}"/> over <see cref="char"/>.</summary>
    public static Series<NaValue<char>> ReadNaCharValues(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
    {
        return ReadValues(ref reader, length, format, (ref r) =>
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

    /// <summary>Reads a series of <see cref="bool"/> from <paramref name="reader"/>.</summary>
    public static Series<bool> ReadBooleanValues(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
    {
        return ReadValues(ref reader, length, format, (ref r) =>
        {
            if (r.TokenType == JsonTokenType.True)
            {
                return true;
            }

            if (r.TokenType == JsonTokenType.False)
            {
                return false;
            }

            throw new JsonException("Expected boolean value");
        });
    }

    /// <summary>Reads an NA-aware series of <see cref="NaValue{T}"/> over <see cref="bool"/>.</summary>
    public static Series<NaValue<bool>> ReadNaBooleanValues(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
    {
        return ReadValues(ref reader, length, format, (ref r) =>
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

            throw new JsonException("Expected boolean value");
        });
    }


    internal static bool TryGetFloatingPointFromString<T>(ref Utf8JsonReader r, out T value)
        where T : struct, INumber<T>
    {
        if (NumericsNumberHelper.IsKnownFloatingPointIeee754Type<T>() && r.TokenType == JsonTokenType.String)
        {
            var str = r.GetString();

            if (str is not null)
            {
                if (str.Equals(NaValue.NanValueLabel, StringComparison.OrdinalIgnoreCase)
                    || str.Equals(NaValue.NaValueLabel, StringComparison.OrdinalIgnoreCase))
                {
                    if (typeof(T) == typeof(float))
                    {
                        value = T.CreateChecked(float.NaN);
                        return true;
                    }

                    if (typeof(T) == typeof(double))
                    {
                        value = T.CreateChecked(double.NaN);
                        return true;
                    }

                    if (typeof(T) == typeof(Half))
                    {
                        value = T.CreateChecked(Half.NaN);
                        return true;
                    }
                }

                if (str.Equals("Infinity", StringComparison.OrdinalIgnoreCase))
                {
                    if (typeof(T) == typeof(float))
                    {
                        value = T.CreateChecked(float.PositiveInfinity);
                        return true;
                    }

                    if (typeof(T) == typeof(double))
                    {
                        value = T.CreateChecked(double.PositiveInfinity);
                        return true;
                    }

                    if (typeof(T) == typeof(Half))
                    {
                        value = T.CreateChecked(Half.PositiveInfinity);
                        return true;
                    }
                }

                if (str.Equals("-Infinity", StringComparison.OrdinalIgnoreCase))
                {
                    if (typeof(T) == typeof(float))
                    {
                        value = T.CreateChecked(float.NegativeInfinity);
                        return true;
                    }

                    if (typeof(T) == typeof(double))
                    {
                        value = T.CreateChecked(double.NegativeInfinity);
                        return true;
                    }

                    if (typeof(T) == typeof(Half))
                    {
                        value = T.CreateChecked(Half.NegativeInfinity);
                        return true;
                    }
                }
            }
        }

        value = default;
        return false;
    }
}
