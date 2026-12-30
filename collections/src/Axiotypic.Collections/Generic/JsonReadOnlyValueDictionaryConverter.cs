// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Reads and writes a <see cref="ReadOnlyValueDictionary{TKey, TValue}"/> as a JSON object.
/// </summary>
public sealed class JsonReadOnlyValueDictionaryConverter<TKey, TValue> : JsonConverter<ReadOnlyValueDictionary<TKey, TValue>>, ICollectionJsonConverter
    where TKey : notnull
{
    private static readonly CollectionJsonInfo<ReadOnlyValueDictionary<TKey, TValue>> s_info = new(static options =>
        JsonMetadataServices.CreateImmutableDictionaryInfo<ReadOnlyValueDictionary<TKey, TValue>, TKey, TValue>(
            options, CollectionJsonContext.Dictionary<ReadOnlyValueDictionary<TKey, TValue>, TKey, TValue>(options),
            static items => new(items)));

    /// <inheritdoc/>
    public override ReadOnlyValueDictionary<TKey, TValue>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return JsonSerializer.Deserialize(ref reader, s_info.Get(options));
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, ReadOnlyValueDictionary<TKey, TValue> value, JsonSerializerOptions options)
    {
        JsonSerializer.Serialize(writer, value, s_info.Get(options));
    }

    JsonTypeInfo ICollectionJsonConverter.CreateContentsInfo(JsonSerializerOptions options)
    {
        return s_info.Create(options);
    }
}
