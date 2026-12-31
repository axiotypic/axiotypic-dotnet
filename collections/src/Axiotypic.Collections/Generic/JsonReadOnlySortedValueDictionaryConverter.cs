// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Reads and writes a <see cref="ReadOnlySortedValueDictionary{TKey, TValue}"/> as a JSON object.
/// </summary>
public sealed class JsonReadOnlySortedValueDictionaryConverter<TKey, TValue> : JsonConverter<ReadOnlySortedValueDictionary<TKey, TValue>>, ICollectionJsonConverter
    where TKey : notnull
{
    private static readonly CollectionJsonInfo<SortedDictionary<TKey, TValue>> s_read = new(static options =>
        GetInfo(options, static () => new SortedDictionary<TKey, TValue>()));
    private static readonly CollectionJsonInfo<ReadOnlySortedValueDictionary<TKey, TValue>> s_write = new(static options =>
        GetInfo<ReadOnlySortedValueDictionary<TKey, TValue>>(options, null));

    /// <inheritdoc/>
    public override ReadOnlySortedValueDictionary<TKey, TValue>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        // Use the sorted comparer while reading so even distinct JSON names that compare equal keep the last value.
        var entries = JsonSerializer.Deserialize(ref reader, s_read.Get(options));
        return entries is null ? null : new(entries);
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

    JsonTypeInfo ICollectionJsonConverter.CreateContentsInfo(JsonSerializerOptions options)
    {
        var contents = CollectionJsonContext.Dictionary<ReadOnlySortedValueDictionary<TKey, TValue>, TKey, TValue>(
            options, convertKey: ArrivalNameConverter.Wrap);

        // A caller's converter can leave the names as they are, so remove marks only if this contract adds them.
        var hasMarks = contents.KeyInfo?.Converter is ArrivalNameConverter;
        return JsonMetadataServices.CreateImmutableDictionaryInfo<ReadOnlySortedValueDictionary<TKey, TValue>, TKey, TValue>(
            options, contents,
            items =>
            {
                // As in Read, distinct JSON names that compare equal keep the last value or count as duplicates.
                var entries = new SortedDictionary<TKey, TValue>();
                foreach (var (arrival, value) in items)
                {
                    var key = hasMarks
                        ? (TKey)(object)ArrivalNameConverter.Remove((string)(object)arrival, options)
                        : arrival;
                    if (!entries.TryAdd(key, value))
                    {
                        entries[key] = options.AllowDuplicateProperties
                            ? value
                            : throw new JsonException("Duplicate properties not allowed during deserialization.");
                    }
                }

                return new(entries);
            });
    }
}
