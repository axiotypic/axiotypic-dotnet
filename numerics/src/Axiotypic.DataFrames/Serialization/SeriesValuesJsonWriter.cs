// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>
/// Writes the values of a series to JSON.
/// </summary>
public static class SeriesValuesJsonWriter
{
    /// <summary>
    /// Writes the values of a series to JSON.
    /// </summary>
    /// <param name="writer">The <see cref="Utf8JsonWriter"/> used to write the JSON.</param>
    /// <param name="series">The series to serialize.</param>
    /// <param name="options">Not used. The form of an element depends only on its type.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>,
    /// <paramref name="series"/> is <see langword="null"/>, or
    /// <paramref name="options"/> is <see langword="null"/>.</exception>
    public static void WriteValues(Utf8JsonWriter writer, IReadOnlySeries series, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(series);
        JsonExceptionHelper.ThrowIfWideInteger(series.DataType);
        ArgumentNullException.ThrowIfNull(options);

        if (!SeriesJsonCodec.TryGet(series.DataType, out var codec) || !codec.TryWriteValues(writer, series, options))
        {
            throw new JsonException("Unsupported series type");
        }
    }

    /// <summary>Writes the values of a strongly-typed <see cref="IReadOnlySeries{T}"/> to <paramref name="writer"/>.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="series">The series to write.</param>
    /// <param name="options">Not used. The form of an element depends only on its type.</param>
    public static void WriteValues<T>(Utf8JsonWriter writer, IReadOnlySeries<T> series, JsonSerializerOptions options)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(series);
        JsonExceptionHelper.ThrowIfWideInteger(series.DataType);
        JsonExceptionHelper.ThrowIfLengthExceedsSerializationLimit(series.Length);

        writer.WriteStartObject();

        writer.WriteString(DataFramePropertyNames.DataType, Series.GetDataTypeLabel(series.DataType));

        writer.WriteNumber(DataFramePropertyNames.Length, series.Length);

        writer.WritePropertyName(DataFramePropertyNames.Values);

        writer.WriteStartArray();

        if (series.Length > 0)
        {
            SeriesJsonCodecOf<T>.Get("series").WriteValues(writer, series.AsReadOnlySpan());
        }

        writer.WriteEndArray();

        writer.WriteEndObject();
    }

    /// <summary>
    /// Writes a series value to JSON.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="options">Not used. The form of a value depends only on its type.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="JsonException">JSON does not support <typeparamref name="T"/>, or the value has a lone surrogate character.</exception>
    /// <exception cref="NotSupportedException"><paramref name="value"/> is a 128-bit integer.</exception>
    public static void WriteValue<T>(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);

        SeriesJsonCodecOf<T>.Get("value").WriteValue(writer, value);
    }
}
