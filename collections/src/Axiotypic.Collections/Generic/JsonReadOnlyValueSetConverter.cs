// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Reads and writes a <see cref="ReadOnlyValueSet{T}"/> as a JSON array.
/// </summary>
public sealed class JsonReadOnlyValueSetConverter<T> : JsonConverter<ReadOnlyValueSet<T>>, ICollectionJsonConverter
{
    private static readonly CollectionJsonInfo<ReadOnlyValueSet<T>> s_info = new(static options =>
        JsonMetadataServices.CreateImmutableEnumerableInfo<ReadOnlyValueSet<T>, T>(
            options, CollectionJsonContext.Sequence<ReadOnlyValueSet<T>, T>(options),
            static items => new(items)));

    /// <inheritdoc/>
    public override ReadOnlyValueSet<T>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return JsonSerializer.Deserialize(ref reader, s_info.Get(options));
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, ReadOnlyValueSet<T> value, JsonSerializerOptions options)
    {
        JsonSerializer.Serialize(writer, value, s_info.Get(options));
    }

    JsonTypeInfo ICollectionJsonConverter.CreateContentsInfo(JsonSerializerOptions options)
    {
        return s_info.Create(options);
    }
}
