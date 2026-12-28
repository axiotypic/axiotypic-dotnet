// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>
/// JSON deserialization helpers for <see cref="ICategorySet"/> /
/// <see cref="CategorySet{T}"/>. Reads the data-type tag from the JSON object
/// and dispatches to the appropriate strongly-typed reader.
/// </summary>
public static class CategorySetJsonReader
{
    /// <summary>Reads a category set from its type tag, values and optional length and order flag.</summary>
    /// <remarks>The tag must precede the values. The length and order flag may follow them.</remarks>
    /// <exception cref="JsonException">The set is incomplete or invalid, or an ordered set contains a missing value.</exception>
    public static ICategorySet? Read(ref Utf8JsonReader reader)
    {
        var (codec, values, ordered) = SeriesValuesJsonReader.ReadTaggedValues(
            ref reader, SeriesJsonFormat.Default, categorySet: true);
        return codec.CreateCategorySet(values, ordered);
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
