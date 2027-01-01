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
/// <para>
/// The parameterless constructor must create an empty collection. Each item gets its key from that collection. The
/// converter passes exceptions from its key selector through. System.Text.Json can wrap its own errors in
/// <see cref="JsonException"/>, for example when the selector calls <see cref="JsonElement.GetGuid"/> on a value of the
/// wrong kind or format. <see cref="Exception.InnerException"/> is then the original.
/// </para>
/// <para>
/// If two items have the same key, reading throws <see cref="JsonException"/>. The message gives the index of the later
/// item in the array, counted from 0, but not its key. <see cref="JsonException.Path"/> leads to the collection and can
/// end with the same index.
/// </para>
/// <para>
/// If this collection is inside another that is read by its own converter, such as a
/// <see cref="ReadOnlyValueCollection{T}"/>, the path starts at the nearest one and not at the root of the document. To
/// get the whole path, call <see cref="JsonTypeInfoResolverExtensions.WithValueCollections"/> on the resolver in the
/// options.
/// </para>
/// </remarks>
public sealed class JsonKeyedValueCollectionConverter<TCollection, TKey, TValue> : JsonConverter<TCollection>, ICollectionJsonConverter
    where TCollection : ReadOnlyKeyedValueCollection<TKey, TValue>, new()
    where TKey : notnull
{
    private static readonly CollectionJsonInfo<TCollection> s_info = new(static options =>
        CreateInfo(options, static (_, index) => new RepeatedKeyException(index)));

    /// <inheritdoc/>
    public override TCollection? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        try
        {
            return JsonSerializer.Deserialize(ref reader, s_info.Get(options));
        }
        catch (RepeatedKeyException exception)
        {
            // This path starts at the collection. The serializer gives a new exception the path to the collection. That
            // path starts at the document's root, or at the nearest outer collection that a converter reads.
            throw new JsonException(exception.Message);
        }
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, TCollection value, JsonSerializerOptions options)
    {
        JsonSerializer.Serialize(writer, value, s_info.Get(options));
    }

    JsonTypeInfo ICollectionJsonConverter.CreateContentsInfo(JsonSerializerOptions options)
    {
        // The serializer reads the contents itself here, so it sets the whole path.
        return CreateInfo(options, static (items, index) =>
        {
            // The serializer can end the path with the number of items in its list. Leave only those before the repeat,
            // so that the path names the same item as the message.
            if (items is List<TValue> read)
            {
                read.RemoveRange(index, read.Count - index);
            }

            return new JsonException(RepeatedKeyMessage(index));
        });
    }

    private static JsonTypeInfo<TCollection> CreateInfo(
        JsonSerializerOptions options, Func<IEnumerable<TValue>, int, JsonException> repeatedKey)
    {
        return JsonMetadataServices.CreateImmutableEnumerableInfo<TCollection, TValue>(
            options, CollectionJsonContext.Sequence<TCollection, TValue>(options),
            items => ReadOnlyKeyedValueCollection<TKey, TValue>.FromItems<TCollection>(items, repeatedKey));
    }

    // The key can hold private data from the JSON, so the message leaves it out.
    private static string RepeatedKeyMessage(int index)
    {
        return $"The item at index {index} has the same key as an earlier item.";
    }

    // Tells Read that the collection itself refused an item, and not a converter inside it.
    private sealed class RepeatedKeyException(int index) : JsonException(RepeatedKeyMessage(index));
}
