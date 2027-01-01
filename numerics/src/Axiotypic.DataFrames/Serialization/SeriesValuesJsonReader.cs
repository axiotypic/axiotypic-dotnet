// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Text.Json;
using Axiotypic.Collections.Memory;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Serialization;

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
    /// <summary>Reads a series from the type tag and array of values in a JSON object.</summary>
    /// <remarks>The type tag must precede the values. An optional length may come before or after them.</remarks>
    public static Series? ReadValues(ref Utf8JsonReader reader, SeriesJsonFormat format)
    {
        return ReadTaggedValues(ref reader, format, categorySet: false).Values;
    }

    // Series and category sets share the same representation. Only a set may specify an order.
    internal static (SeriesJsonCodec Codec, Series Values, bool Ordered) ReadTaggedValues(
        ref Utf8JsonReader reader, SeriesJsonFormat format, bool categorySet)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("Expected start of object");
        }

        var subject = categorySet ? "Category set" : "Series";
        string? dataType = null;
        var length = -1;
        bool? ordered = null;
        SeriesJsonCodec? codec = null;
        Series? values = null;

        while (TryReadPropertyName(ref reader, out var property))
        {
            if (property == DataFramePropertyNames.DataType)
            {
                if (dataType is not null)
                {
                    throw new JsonException($"{subject} data type must be specified only once.");
                }

                dataType = ReadDataType(ref reader);
            }
            else if (property == DataFramePropertyNames.Length)
            {
                if (length >= 0)
                {
                    throw new JsonException($"{subject} length must be specified only once.");
                }

                length = ReadLength(ref reader);
                if (values is not null && values.Length != length)
                {
                    throw new JsonException(categorySet
                        ? "Declared length does not match the number of category set values"
                        : "Declared length does not match the number of values");
                }
            }
            else if (categorySet && property == DataFramePropertyNames.Ordered)
            {
                if (ordered.HasValue)
                {
                    throw new JsonException("Whether a category set is ordered must be specified only once.");
                }

                if (!ReadSkippingComments(ref reader) || reader.TokenType is not (JsonTokenType.True or JsonTokenType.False))
                {
                    throw new JsonException("Whether a category set is ordered must be true or false");
                }

                ordered = reader.GetBoolean();
            }
            else if (property == DataFramePropertyNames.Values)
            {
                if (values is not null)
                {
                    throw new JsonException($"{subject} values must be specified only once.");
                }

                if (dataType is null)
                {
                    throw new JsonException(categorySet
                        ? "Cannot read category set without data type"
                        : "Cannot read series values without data type");
                }

                codec = SeriesJsonCodec.Get(dataType);
                if (!ReadSkippingComments(ref reader) || reader.TokenType != JsonTokenType.StartArray)
                {
                    throw new JsonException("Expected start of array");
                }

                values = codec.ReadValues(ref reader, length, format);
            }
            else
            {
                throw new JsonException($"Unexpected property name: {property}");
            }
        }

        if (codec is null || values is null)
        {
            throw new JsonException(categorySet ? "Cannot read category set" : "Series values must be specified");
        }

        return (codec, values, ordered ?? false);
    }

    internal static string ReadDataType(ref Utf8JsonReader reader)
    {
        if (!ReadSkippingComments(ref reader) || reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("Data type must be specified as a string");
        }

        return reader.GetSchemaName();
    }

    internal static int ReadLength(ref Utf8JsonReader reader)
    {
        if (!ReadSkippingComments(ref reader) || reader.TokenType != JsonTokenType.Number || !reader.TryGetInt32(out var length))
        {
            throw new JsonException("Length must be a valid 32-bit integer");
        }

        return length switch
        {
            < 0 => throw new JsonException("Length must be greater than or equal to zero"),
            > SeriesJsonConstants.MaximumSerializedLength => throw new JsonException(
                $"Length must be less than or equal to {SeriesJsonConstants.MaximumSerializedLength}"),
            _ => length,
        };
    }

    /// <summary>Moves to the next property name, or returns <see langword="false"/> at the end of the object.</summary>
    /// <exception cref="JsonException">The JSON ends first, or the next token is not a short, printable property name.</exception>
    internal static bool TryReadPropertyName(ref Utf8JsonReader reader, [NotNullWhen(true)] out string? name)
    {
        name = null;

        if (!ReadSkippingComments(ref reader))
        {
            throw new JsonException("Expected end of object");
        }

        if (reader.TokenType == JsonTokenType.EndObject)
        {
            return false;
        }

        if (reader.TokenType != JsonTokenType.PropertyName)
        {
            throw new JsonException("Expected property name");
        }

        name = reader.GetSchemaName();
        return true;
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

        Series.ThrowIfNotSupported<T>();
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
                    throw new JsonException("Declared length does not match the number of values");
                }

                return Series.Create(builder.DrainToMemory());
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
    /// <typeparam name="T">
    /// The number type. It can be a 128-bit integer, although the writers and <see cref="ReadValues"/> refuse one.
    /// </typeparam>
    /// <param name="reader">The reader, on the start of the array of values.</param>
    /// <param name="length">The number of values that the array must have, or -1 if it is not known.</param>
    /// <param name="format">The only format, <see cref="SeriesJsonFormat.Default"/>.</param>
    /// <remarks>
    /// If a series cannot hold the element type, this method throws <see cref="ArgumentException"/>
    /// before reading the first value.
    /// </remarks>
    /// <exception cref="JsonException">
    /// The JSON is not an array of valid values, or <paramref name="length"/> is wrong, below -1 or above the limit.
    /// </exception>
    /// <exception cref="NotSupportedException"><paramref name="format"/> is another format.</exception>
    public static Series<T> ReadNumberValues<T>(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
        where T : struct, INumber<T>
    {
        return ReadValues(ref reader, length, format, SeriesJsonScalar.ReadNumber<T>);
    }

    /// <summary>Reads an NA-aware numeric series of <typeparamref name="TSelf"/> over <typeparamref name="T"/> from <paramref name="reader"/>.</summary>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/remarks"/>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/param"/>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/exception"/>
    public static Series<TSelf> ReadNaNumberValues<TSelf, T>(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
        where T : struct, INumber<T>, IMinMaxValue<T>
        where TSelf : struct, INaNumber<TSelf, T>
    {
        return ReadValues(ref reader, length, format, SeriesJsonScalar.ReadNaNumber<TSelf, T>);
    }

    /// <summary>Reads an array of exact decimal numbers and JSON nulls. Each null becomes NA.</summary>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/param"/>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/exception"/>
    public static Series<NaValue<decimal>> ReadNaDecimalValues(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
    {
        return ReadValues(ref reader, length, format, SeriesJsonScalar.ReadNaDecimal);
    }

    /// <summary>Reads a series of <see cref="string"/> from <paramref name="reader"/>.</summary>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/param"/>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/exception"/>
    public static Series<string> ReadStringValues(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
    {
        return ReadValues(ref reader, length, format, SeriesJsonScalar.ReadString);
    }

    /// <summary>Reads an NA-aware series of <see cref="NaValue{T}"/> over <see cref="string"/> from <paramref name="reader"/>.</summary>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/param"/>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/exception"/>
    public static Series<NaValue<string>> ReadNaStringValues(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
    {
        return ReadValues(ref reader, length, format, SeriesJsonScalar.ReadNaString);
    }

    /// <summary>Reads an array of dates in <c>yyyy-MM-dd</c> format.</summary>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/param"/>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/exception"/>
    public static Series<DateOnly> ReadDateOnlyValues(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
    {
        return ReadValues(ref reader, length, format, SeriesJsonScalar.ReadDateOnly);
    }

    /// <summary>Reads an array of dates in <c>yyyy-MM-dd</c> format and JSON nulls for NA.</summary>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/param"/>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/exception"/>
    public static Series<NaValue<DateOnly>> ReadNaDateOnlyValues(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
    {
        return ReadValues(ref reader, length, format, SeriesJsonScalar.ReadNaDateOnly);
    }

    /// <summary>Reads a series of <see cref="DateTime"/> from <paramref name="reader"/>.</summary>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/param"/>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/exception"/>
    public static Series<DateTime> ReadDateTimeValues(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
    {
        return ReadValues(ref reader, length, format, SeriesJsonScalar.ReadDateTime);
    }

    /// <summary>Reads an NA-aware series of <see cref="NaValue{T}"/> over <see cref="DateTime"/> from <paramref name="reader"/>.</summary>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/param"/>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/exception"/>
    public static Series<NaValue<DateTime>> ReadNaDateTimeValues(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
    {
        return ReadValues(ref reader, length, format, SeriesJsonScalar.ReadNaDateTime);
    }

    /// <summary>Reads a series of <see cref="DateTimeOffset"/> from <paramref name="reader"/>.</summary>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/param"/>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/exception"/>
    public static Series<DateTimeOffset> ReadDateTimeOffsetValues(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
    {
        return ReadValues(ref reader, length, format, SeriesJsonScalar.ReadDateTimeOffset);
    }

    /// <summary>Reads an NA-aware series of <see cref="NaValue{T}"/> over <see cref="DateTimeOffset"/>.</summary>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/param"/>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/exception"/>
    public static Series<NaValue<DateTimeOffset>> ReadNaDateTimeOffsetValues(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
    {
        return ReadValues(ref reader, length, format, SeriesJsonScalar.ReadNaDateTimeOffset);
    }

    /// <summary>Reads a series of <see cref="char"/> from <paramref name="reader"/>.</summary>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/param"/>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/exception"/>
    public static Series<char> ReadCharValues(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
    {
        return ReadValues(ref reader, length, format, SeriesJsonScalar.ReadChar);
    }

    /// <summary>Reads an NA-aware series of <see cref="NaValue{T}"/> over <see cref="char"/>.</summary>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/param"/>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/exception"/>
    public static Series<NaValue<char>> ReadNaCharValues(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
    {
        return ReadValues(ref reader, length, format, SeriesJsonScalar.ReadNaChar);
    }

    /// <summary>Reads a series of <see cref="bool"/> from <paramref name="reader"/>.</summary>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/param"/>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/exception"/>
    public static Series<bool> ReadBooleanValues(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
    {
        return ReadValues(ref reader, length, format, SeriesJsonScalar.ReadBoolean);
    }

    /// <summary>Reads an NA-aware series of <see cref="NaValue{T}"/> over <see cref="bool"/>.</summary>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/param"/>
    /// <inheritdoc cref="ReadNumberValues{T}(ref Utf8JsonReader, int, SeriesJsonFormat)" path="/exception"/>
    public static Series<NaValue<bool>> ReadNaBooleanValues(
        ref Utf8JsonReader reader,
        int length,
        SeriesJsonFormat format = default)
    {
        return ReadValues(ref reader, length, format, SeriesJsonScalar.ReadNaBoolean);
    }
}
