// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Reads and writes a <see cref="ReadOnlyValueCollection{T}"/> as a JSON array.
/// </summary>
public sealed class JsonReadOnlyValueCollectionConverter<T> : JsonConverter<ReadOnlyValueCollection<T>>, ICollectionJsonConverter
{
    private static readonly CollectionJsonInfo<ReadOnlyValueCollection<T>> s_info = new(static options =>
        JsonMetadataServices.CreateImmutableEnumerableInfo<ReadOnlyValueCollection<T>, T>(
            options, CollectionJsonContext.Sequence<ReadOnlyValueCollection<T>, T>(options),
            static items => new(items)));

    /// <inheritdoc/>
    public override ReadOnlyValueCollection<T>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return JsonSerializer.Deserialize(ref reader, s_info.Get(options));
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, ReadOnlyValueCollection<T> value, JsonSerializerOptions options)
    {
        JsonSerializer.Serialize(writer, value, s_info.Get(options));
    }

    JsonTypeInfo ICollectionJsonConverter.CreateContentsInfo(JsonSerializerOptions options)
    {
        return s_info.Create(options);
    }
}
