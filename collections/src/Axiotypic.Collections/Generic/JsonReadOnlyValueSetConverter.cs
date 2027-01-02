// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Reads and writes a <see cref="ReadOnlyValueSet{T}"/> as a JSON array.
/// </summary>
/// <remarks>
/// The JSON does not say how the set compared its items. To choose a comparer for the sets that are read, create a
/// converter with it and add that converter to <see cref="JsonSerializerOptions.Converters"/>. If the comparer treats two
/// items in the array as equal, the set keeps the first.
/// <see cref="JsonSerializerOptions.AllowDuplicateProperties"/> does not apply to an array.
/// </remarks>
public sealed class JsonReadOnlyValueSetConverter<T> : JsonConverter<ReadOnlyValueSet<T>>, ICollectionJsonConverter
{
    private readonly CollectionJsonInfo<ReadOnlyValueSet<T>> _info;

    /// <summary>
    /// Initializes a converter that reads sets with the default comparer.
    /// </summary>
    public JsonReadOnlyValueSetConverter()
        : this(null)
    {
    }

    /// <summary>
    /// Initializes a converter that reads sets with the specified comparer.
    /// </summary>
    /// <param name="comparer">
    /// The comparer of each set that is read, or <see langword="null"/> for the default. It does not affect writing.
    /// </param>
    public JsonReadOnlyValueSetConverter(IEqualityComparer<T>? comparer)
    {
        _info = new(options => JsonMetadataServices.CreateImmutableEnumerableInfo<ReadOnlyValueSet<T>, T>(
            options, CollectionJsonContext.Sequence<ReadOnlyValueSet<T>, T>(options),
            items => new(new HashSet<T>(items, comparer))));
    }

    /// <inheritdoc/>
    public override ReadOnlyValueSet<T>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return JsonSerializer.Deserialize(ref reader, _info.Get(options));
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, ReadOnlyValueSet<T> value, JsonSerializerOptions options)
    {
        JsonSerializer.Serialize(writer, value, _info.Get(options));
    }

    JsonTypeInfo ICollectionJsonConverter.CreateContentsInfo(JsonSerializerOptions options)
    {
        return _info.Create(options);
    }
}
