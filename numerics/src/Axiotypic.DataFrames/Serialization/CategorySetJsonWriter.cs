// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>
/// JSON serialization helpers for <see cref="IReadOnlyCategorySet"/>. The
/// type-erased entry point dispatches to the appropriate strongly-typed
/// writer by element type.
/// </summary>
public static class CategorySetJsonWriter
{
    /// <summary>Writes <paramref name="categorySet"/> to <paramref name="writer"/> using a type-aware dispatch.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="categorySet"/> is <see langword="null"/>.</exception>
    public static void WriteCategorySet(
        Utf8JsonWriter writer,
        IReadOnlyCategorySet categorySet,
        JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(categorySet);

        // The interface does not name the element type, so ask each codec.
        foreach (var codec in SeriesJsonCodec.All)
        {
            if (codec.TryWriteCategorySet(writer, categorySet, options))
            {
                return;
            }
        }

        throw categorySet is IReadOnlyCategorySet<Int128>
                or IReadOnlyCategorySet<UInt128>
                or IReadOnlyCategorySet<NaInt<Int128>>
                or IReadOnlyCategorySet<NaInt<UInt128>>
            ? JsonExceptionHelper.WideIntegerNotSupported()
            : new JsonException("Unsupported series type");
    }

    /// <summary>Writes a strongly-typed category set of <typeparamref name="T"/> to <paramref name="writer"/>.</summary>
    public static void WriteCategorySet<T>(Utf8JsonWriter writer, IReadOnlyCategorySet<T> categorySet, JsonSerializerOptions options)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(categorySet);

        var dataType = Series.GetDataType<T>();

        // Before anything is written: an empty set has no value for the element writer to refuse.
        JsonExceptionHelper.ThrowIfWideInteger(dataType);
        JsonExceptionHelper.ThrowIfLengthExceedsSerializationLimit(categorySet.Count);

        writer.WriteStartObject();

        writer.WriteString(
            DataFramePropertyNames.DataType,
            Series.GetDataTypeLabel(dataType));

        writer.WriteNumber(DataFramePropertyNames.Length, categorySet.Count);

        // Written only for an ordered set, so the payload of an unordered set is unchanged. It comes
        // before the values so that a reader knows what their order means when it reaches them.
        if (categorySet.IsOrdered)
        {
            writer.WriteBoolean(DataFramePropertyNames.Ordered, true);
        }

        writer.WritePropertyName(DataFramePropertyNames.Values);

        writer.WriteStartArray();

        foreach (var value in categorySet)
        {
            SeriesValuesJsonWriter.WriteValue(writer, value ?? throw JsonExceptionHelper.NullString(), options);
        }

        writer.WriteEndArray();

        writer.WriteEndObject();
    }
}
