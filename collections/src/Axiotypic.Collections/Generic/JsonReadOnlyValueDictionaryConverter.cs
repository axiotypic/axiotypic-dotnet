// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Reads and writes a <see cref="ReadOnlyValueDictionary{TKey, TValue}"/> as a JSON object.
/// </summary>
/// <remarks>
/// The JSON does not say how the dictionary compared its keys. To choose a comparer for the dictionaries that are read,
/// create a converter with it and add that converter to <see cref="JsonSerializerOptions.Converters"/>. If the comparer
/// treats two names as equal, the dictionary keeps the first name and the last value. If
/// <see cref="JsonSerializerOptions.AllowDuplicateProperties"/> is <see langword="false"/>, reading throws
/// <see cref="JsonException"/> instead.
/// </remarks>
public sealed class JsonReadOnlyValueDictionaryConverter<TKey, TValue> : JsonConverter<ReadOnlyValueDictionary<TKey, TValue>>, ICollectionJsonConverter
    where TKey : notnull
{
    private static readonly CollectionJsonInfo<ReadOnlyValueDictionary<TKey, TValue>> s_info = new(static options =>
        JsonMetadataServices.CreateImmutableDictionaryInfo<ReadOnlyValueDictionary<TKey, TValue>, TKey, TValue>(
            options, CollectionJsonContext.Dictionary<ReadOnlyValueDictionary<TKey, TValue>, TKey, TValue>(options),
            static items => new(items)));

    private readonly IEqualityComparer<TKey>? _comparer;

    // Null for the default comparer, which the serializer applies itself.
    private readonly CollectionJsonInfo<Dictionary<TKey, TValue>>? _read;

    /// <summary>
    /// Initializes a converter that reads dictionaries with the default comparer.
    /// </summary>
    public JsonReadOnlyValueDictionaryConverter()
        : this(null)
    {
    }

    /// <summary>
    /// Initializes a converter that reads dictionaries with the specified comparer.
    /// </summary>
    /// <param name="comparer">
    /// The comparer that finds the keys of each dictionary that is read, or <see langword="null"/> for the default. It
    /// does not affect writing.
    /// </param>
    public JsonReadOnlyValueDictionaryConverter(IEqualityComparer<TKey>? comparer)
    {
        if (comparer is null || ReferenceEquals(comparer, EqualityComparer<TKey>.Default))
        {
            return;
        }

        _comparer = comparer;
        _read = new(options => JsonMetadataServices.CreateDictionaryInfo<Dictionary<TKey, TValue>, TKey, TValue>(
            options, CollectionJsonContext.Dictionary<Dictionary<TKey, TValue>, TKey, TValue>(options, CreateEntries)));
    }

    /// <inheritdoc/>
    public override ReadOnlyValueDictionary<TKey, TValue>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (_read is null)
        {
            return JsonSerializer.Deserialize(ref reader, s_info.Get(options));
        }

        // Use the comparer while reading so that distinct JSON names that compare equal keep the last value.
        var entries = JsonSerializer.Deserialize(ref reader, _read.Get(options));
        return entries is null ? null : new(entries, _comparer);
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, ReadOnlyValueDictionary<TKey, TValue> value, JsonSerializerOptions options)
    {
        JsonSerializer.Serialize(writer, value, s_info.Get(options));
    }

    private Dictionary<TKey, TValue> CreateEntries()
    {
        return new(_comparer);
    }

    JsonTypeInfo? ICollectionJsonConverter.CreateContentsInfo(JsonSerializerOptions options)
    {
        return _comparer is null
            ? s_info.Create(options)
            : CollectionJsonContext.MergedDictionary<ReadOnlyValueDictionary<TKey, TValue>, TKey, TValue, Dictionary<TKey, TValue>>(
                options, CreateEntries, entries => new(entries, _comparer), requireArrivalOrder: true);
    }
}
