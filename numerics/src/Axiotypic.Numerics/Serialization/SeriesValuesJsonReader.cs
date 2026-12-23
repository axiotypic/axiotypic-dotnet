// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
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

        while (TryReadPropertyName(ref reader, out var property))
        {
            if (property == NumericsPropertyNames.DataType)
            {
                if (seenDataType)
                {
                    throw new JsonException("Series data type must be specified only once.");
                }

                seenDataType = true;

                dataType = ReadDataType(ref reader);
            }
            else if (property == NumericsPropertyNames.Length)
            {
                if (seenLength)
                {
                    throw new JsonException("Series length must be specified only once.");
                }

                seenLength = true;

                length = ReadLength(ref reader);

                if (series is not null && series.Length != length)
                {
                    throw new JsonException("Declared length does not match the number of values");
                }
            }
            else if (property == NumericsPropertyNames.Values)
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

                var codec = SeriesJsonCodec.Get(dataType);

                if (!ReadSkippingComments(ref reader) || reader.TokenType != JsonTokenType.StartArray)
                {
                    throw new JsonException("Expected start of array");
                }

                series = codec.ReadValues(ref reader, length, format);
            }
            else
            {
                throw new JsonException($"Unexpected property name: {property}");
            }
        }

        if (series is null)
        {
            throw new JsonException("Series values must be specified");
        }

        return series;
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
    /// <typeparam name="T">
    /// The number type. It can be a 128-bit integer, although the writers and <see cref="ReadValues"/> refuse one.
    /// </typeparam>
    /// <param name="reader">The reader, on the start of the array of values.</param>
    /// <param name="length">The number of values that the array must have, or -1 if it is not known.</param>
    /// <param name="format">The only format, <see cref="SeriesJsonFormat.Default"/>.</param>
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
