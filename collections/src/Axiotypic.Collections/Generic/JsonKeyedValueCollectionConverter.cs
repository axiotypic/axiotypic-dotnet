// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Reads and writes a concrete <see cref="ReadOnlyKeyedValueCollection{TKey,TValue}"/> as a JSON array.
/// Apply <see cref="JsonConverterAttribute"/> to the concrete type or register this converter in the options.
/// </summary>
/// <remarks>
/// The parameterless constructor must create an empty collection. Each item gets its key from that collection.
/// A repeated key throws <see cref="ArgumentException"/>.
/// </remarks>
public sealed class JsonKeyedValueCollectionConverter<TCollection, TKey, TValue> : JsonConverter<TCollection>, ICollectionJsonConverter
    where TCollection : ReadOnlyKeyedValueCollection<TKey, TValue>, new()
    where TKey : notnull
{
    private static readonly CollectionJsonInfo<TCollection> s_info = new(static options =>
        JsonMetadataServices.CreateImmutableEnumerableInfo<TCollection, TValue>(
            options, CollectionJsonContext.Sequence<TCollection, TValue>(options),
            ReadOnlyKeyedValueCollection<TKey, TValue>.FromItems<TCollection>));

    /// <inheritdoc/>
    public override TCollection? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return JsonSerializer.Deserialize(ref reader, s_info.Get(options));
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, TCollection value, JsonSerializerOptions options)
    {
        JsonSerializer.Serialize(writer, value, s_info.Get(options));
    }

    JsonTypeInfo ICollectionJsonConverter.CreateContentsInfo(JsonSerializerOptions options)
    {
        return s_info.Create(options);
    }
}
