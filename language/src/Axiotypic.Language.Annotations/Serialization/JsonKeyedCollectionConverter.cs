// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Language.Annotations.Serialization;

// Read-only types build a new value from the array. The public converter also serves mutable collections.
internal interface IKeyedCollectionFactory<TCollection, TItem>
{
    TCollection FromItems(IEnumerable<TItem> items);
}

/// <summary>
/// Reads and writes a collection as a JSON array. Throws a <see cref="JsonException"/> for an item that the
/// collection refuses, such as one with a repeated name.
/// </summary>
public sealed class JsonKeyedCollectionConverter<TCollection, TItem, TItemConverter> : JsonConverter<TCollection>
    where TCollection : ICollection<TItem>, new()
    where TItemConverter : JsonConverter<TItem>, new()
{
    private static readonly TItemConverter s_itemConverter = new();

    /// <inheritdoc/>
    public override TCollection Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            throw new JsonException($"Expected an array of {typeof(TItem).Name} values.");
        }

        var collection = new TCollection();
        var factory = collection as IKeyedCollectionFactory<TCollection, TItem>;
        var items = factory is null ? null : new List<TItem>();

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndArray)
            {
                try
                {
                    return factory is null ? collection : factory.FromItems(items!);
                }
                catch (ArgumentException)
                {
                    throw InvalidItem();
                }
            }

            var item = s_itemConverter.Read(ref reader, typeof(TItem), options)!;

            if (items is not null)
            {
                items.Add(item);
                continue;
            }

            try
            {
                collection.Add(item);
            }
            catch (ArgumentException)
            {
                throw InvalidItem();
            }
        }

        throw new JsonException($"Expected the end of the array of {typeof(TItem).Name} values.");

        // The dictionary exception can include an entire attribute name from the input.
        static JsonException InvalidItem() => new($"Could not add a {typeof(TItem).Name} value.");
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, TCollection value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        writer.WriteStartArray();

        foreach (var item in value)
        {
            s_itemConverter.Write(writer, item, options);
        }

        writer.WriteEndArray();
    }
}
