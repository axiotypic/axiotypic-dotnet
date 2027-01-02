// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Reads and writes a <see cref="ReadOnlySortedValueDictionary{TKey, TValue}"/> as a JSON object.
/// </summary>
/// <remarks>
/// The JSON does not say how the dictionary compared its keys. To choose a comparer for the dictionaries that are read,
/// create a converter with it and add that converter to <see cref="JsonSerializerOptions.Converters"/>. If the comparer
/// treats two names as equal, the dictionary keeps the first name and the last value. If
/// <see cref="JsonSerializerOptions.AllowDuplicateProperties"/> is <see langword="false"/>, reading throws
/// <see cref="JsonException"/> instead.
/// </remarks>
public sealed class JsonReadOnlySortedValueDictionaryConverter<TKey, TValue> : JsonConverter<ReadOnlySortedValueDictionary<TKey, TValue>>, ICollectionJsonConverter
    where TKey : notnull
{
    private static readonly CollectionJsonInfo<ReadOnlySortedValueDictionary<TKey, TValue>> s_write = new(static options =>
        GetInfo<ReadOnlySortedValueDictionary<TKey, TValue>>(options, null));

    private readonly IComparer<TKey>? _comparer;
    private readonly CollectionJsonInfo<SortedDictionary<TKey, TValue>> _read;

    /// <summary>
    /// Initializes a converter that reads dictionaries with the default comparer.
    /// </summary>
    public JsonReadOnlySortedValueDictionaryConverter()
        : this(null)
    {
    }

    /// <summary>
    /// Initializes a converter that reads dictionaries with the specified comparer.
    /// </summary>
    /// <param name="comparer">
    /// The comparer that sorts and finds the keys of each dictionary that is read, or <see langword="null"/> for the
    /// default. It does not affect writing.
    /// </param>
    public JsonReadOnlySortedValueDictionaryConverter(IComparer<TKey>? comparer)
    {
        _comparer = ReferenceEquals(comparer, Comparer<TKey>.Default) ? null : comparer;
        _read = new(options => GetInfo(options, CreateEntries));
    }

    /// <inheritdoc/>
    public override ReadOnlySortedValueDictionary<TKey, TValue>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        // Use the sorted comparer while reading so even distinct JSON names that compare equal keep the last value.
        var entries = JsonSerializer.Deserialize(ref reader, _read.Get(options));
        return entries is null ? null : new(entries, _comparer);
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, ReadOnlySortedValueDictionary<TKey, TValue> value, JsonSerializerOptions options)
    {
        JsonSerializer.Serialize(writer, value, s_write.Get(options));
    }

    private static JsonTypeInfo<TDictionary> GetInfo<TDictionary>(JsonSerializerOptions options, Func<TDictionary>? create)
        where TDictionary : IDictionary<TKey, TValue>
    {
        return JsonMetadataServices.CreateIDictionaryInfo<TDictionary, TKey, TValue>(
            options, CollectionJsonContext.Dictionary<TDictionary, TKey, TValue>(options, create));
    }

    private SortedDictionary<TKey, TValue> CreateEntries()
    {
        return new(_comparer);
    }

    JsonTypeInfo? ICollectionJsonConverter.CreateContentsInfo(JsonSerializerOptions options)
    {
        return CollectionJsonContext.MergedDictionary<ReadOnlySortedValueDictionary<TKey, TValue>, TKey, TValue, SortedDictionary<TKey, TValue>>(
            options, CreateEntries, entries => new(entries, _comparer), requireArrivalOrder: _comparer is not null);
    }
}
