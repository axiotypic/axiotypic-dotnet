// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.Collections.Generic;

public class RepeatedKeyTests
{
    // Every way to read a keyed collection: through its converter or through the resolver that describes its contents,
    // each with reflection and with a generated context.
    private static readonly Dictionary<string, JsonSerializerOptions> s_readers = new()
    {
        ["converter, reflection"] = new() { TypeInfoResolver = new DefaultJsonTypeInfoResolver() },
        ["converter, generated"] = new() { TypeInfoResolver = RepeatedKeyJsonContext.Default },
        ["resolver, reflection"] = new() { TypeInfoResolver = new DefaultJsonTypeInfoResolver().WithValueCollections() },
        ["resolver, generated"] = new() { TypeInfoResolver = RepeatedKeyJsonContext.Default.WithValueCollections() },
    };

    public static TheoryData<string> Readers => [.. s_readers.Keys];

    [Fact]
    public void Constructors_reject_a_repeated_key()
    {
        KeyValuePair<string, int>[] entries = [new("a", 1), new("a", 2)];

        _ = Assert.Throws<ArgumentException>(() => new ValueDictionary<string, int>(entries));
        _ = Assert.Throws<ArgumentException>(() => new ReadOnlyValueDictionary<string, int>(entries));
        _ = Assert.Throws<ArgumentException>(() => new ReadOnlySortedValueDictionary<string, int>(entries));
        _ = Assert.Throws<ArgumentException>(() => new KeyedByFirstLetter(["apple", "avocado"]));
    }

    [Fact]
    public void Constructors_reject_different_keys_that_the_new_comparer_treats_as_equal()
    {
        var source = new Dictionary<string, int> { ["a"] = 1, ["A"] = 2 };
        var sorted = new SortedDictionary<string, int>(source, StringComparer.Ordinal);

        _ = Assert.Throws<ArgumentException>(() => new ReadOnlyValueDictionary<string, int>(source, StringComparer.OrdinalIgnoreCase));
        _ = Assert.Throws<ArgumentException>(() => new ReadOnlySortedValueDictionary<string, int>(source, StringComparer.OrdinalIgnoreCase));
        _ = Assert.Throws<ArgumentException>(() => new ReadOnlySortedValueDictionary<string, int>(sorted, StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void Json_can_reject_repeated_keys_in_both_kinds_of_dictionary()
    {
        const string Json = """{"a":1,"a":2}""";
        var options = new JsonSerializerOptions { AllowDuplicateProperties = false };

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ReadOnlyValueDictionary<string, int>>(Json, options));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ReadOnlySortedValueDictionary<string, int>>(Json, options));
    }

    [Fact]
    public void Json_keeps_the_last_value_in_a_dictionary()
    {
        const string Json = """{"a":1,"a":2}""";

        Assert.Equal(2, JsonSerializer.Deserialize<ValueDictionary<string, int>>(Json)!["a"]);
        Assert.Equal(2, JsonSerializer.Deserialize<ReadOnlyValueDictionary<string, int>>(Json)!["a"]);
        Assert.Equal(2, JsonSerializer.Deserialize<ReadOnlySortedValueDictionary<string, int>>(Json)!["a"]);
    }

    [Theory]
    [MemberData(nameof(Readers))]
    public async Task Json_that_repeats_a_key_in_a_keyed_collection_names_the_item_and_the_collection(string reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        await AssertRepeatedKey<KeyedByFirstLetter>("""["apple","avocado"]""", 1, "$", reader);
        await AssertRepeatedKey<KeyedByFirstLetter>("""["apple","banana","cherry","blueberry","avocado"]""", 3, "$", reader);
        await AssertRepeatedKey<Basket>("""{"Name":"a","Fruit":["apple","banana","avocado"],"Next":null}""", 2, "$.Fruit", reader);
        await AssertRepeatedKey<Basket>(
            """{"Name":"a","Fruit":["apple"],"Next":{"Name":"b","Fruit":["banana","blueberry"],"Next":null}}""", 1, "$.Next.Fruit", reader);
        await AssertRepeatedKey<Basket[]>(
            """[{"Name":"a","Fruit":[],"Next":null},{"Name":"b","Fruit":["banana","blueberry"],"Next":null}]""", 1, "$[1].Fruit", reader);
    }

    [Theory]
    [MemberData(nameof(Readers))]
    public async Task The_path_to_a_collection_inside_another_starts_at_the_root_only_with_the_resolver(string reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var resolver = reader.StartsWith("resolver", StringComparison.Ordinal);
        await AssertRepeatedKey<Market>(
            """{"Stalls":[{"Name":"a","Fruit":[]},{"Name":"b","Fruit":["apple","avocado"]}],"Baskets":[]}""", 1,
            resolver ? "$.Stalls[1].Fruit" : "$[1].Fruit", reader);
        await AssertRepeatedKey<Market>(
            """{"Stalls":[],"Baskets":[{"Name":"a","Fruit":["apple","banana","avocado"],"Next":null}]}""", 2,
            resolver ? "$.Baskets[0].Fruit" : "$[0].Fruit", reader);
        // A mutable collection has no converter of its own, so the path goes through it.
        await AssertRepeatedKey<Market>(
            """{"Stalls":[],"Baskets":[],"Mutable":[{"Name":"a","Fruit":["apple","avocado"],"Next":null}]}""", 1,
            "$.Mutable[0].Fruit", reader);
        // The outer collection itself repeats a key, so no collection is around it.
        await AssertRepeatedKey<Market>(
            """{"Stalls":[{"Name":"a","Fruit":[]},{"Name":"a","Fruit":[]}],"Baskets":[]}""", 1, "$.Stalls", reader);
    }

    [Theory]
    [MemberData(nameof(Readers))]
    public void Json_with_distinct_keys_is_read_in_order(string reader)
    {
        const string Json = """{"Name":"a","Fruit":["cherry","apple","banana"],"Next":{"Name":"b","Fruit":[],"Next":null}}""";

        var basket = JsonSerializer.Deserialize<Basket>(Json, s_readers[reader])!;

        Assert.Equal(["cherry", "apple", "banana"], basket.Fruit!);
        Assert.Equal("banana", basket.Fruit!['b']);
        Assert.Empty(basket.Next!.Fruit!);
        Assert.Equal(Json, JsonSerializer.Serialize(basket, s_readers[reader]));
    }

    [Theory]
    [MemberData(nameof(Readers))]
    public void An_exception_from_the_key_selector_reaches_the_caller_of_the_serializer(string reader)
    {
        // The selector refuses the second item, before the third repeats the key of the first.
        var error = Assert.Throws<ArgumentException>(() =>
            JsonSerializer.Deserialize<KeyedByFaultySelector>("""["apple","","avocado"]""", s_readers[reader]));

        Assert.Same(KeyedByFaultySelector.Error, error);
        // A key of null is a fault in the selector too.
        _ = Assert.Throws<ArgumentNullException>(() =>
            JsonSerializer.Deserialize<KeyedByFaultySelector>("""["apple","null"]""", s_readers[reader]));
    }

    [Theory]
    [MemberData(nameof(Readers))]
    public void A_key_of_the_wrong_kind_or_format_is_a_fault_in_the_json(string reader)
    {
        // The serializer recognizes the exceptions that JsonElement throws, and wraps them in its own.
        var kind = Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<KeyedElements>("""[{"id":1}]""", s_readers[reader]));
        var format = Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<KeyedElements>("""[{"id":"abc"}]""", s_readers[reader]));

        _ = Assert.IsType<InvalidOperationException>(kind.InnerException);
        _ = Assert.IsType<FormatException>(format.InnerException);
        // It does not recognize this one, which says that the property is missing.
        _ = Assert.Throws<KeyNotFoundException>(() => JsonSerializer.Deserialize<KeyedElements>("[{}]", s_readers[reader]));
    }

    private static async Task AssertRepeatedKey<T>(string json, int index, string path, string reader)
    {
        // A buffer of one byte makes a stream stop and resume inside the collection.
        foreach (var options in new[] { s_readers[reader], new(s_readers[reader]) { DefaultBufferSize = 1 } })
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
            var read = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<T>(json, options));
            var streamed = await Assert.ThrowsAsync<JsonException>(async () =>
                await JsonSerializer.DeserializeAsync<T>(stream, options, TestContext.Current.CancellationToken).ConfigureAwait(false)).ConfigureAwait(false);

            Assert.Equal($"The item at index {index} has the same key as an earlier item.", read.Message);
            Assert.Equal(read.Message, streamed.Message);
            // When the resolver describes the contents, the serializer adds the item to the path, except from a stream.
            Assert.Equal(reader.StartsWith("resolver", StringComparison.Ordinal) ? $"{path}[{index}]" : path, read.Path);
            Assert.Equal(path, streamed.Path);
        }
    }
}

[JsonConverter(typeof(JsonKeyedValueCollectionConverter<KeyedByFirstLetter, char, string>))]
internal sealed class KeyedByFirstLetter : ReadOnlyKeyedValueCollection<char, string>
{
    public KeyedByFirstLetter()
    {
    }

    public KeyedByFirstLetter(IEnumerable<string> items) : base(items)
    {
    }

    protected override char GetKeyForItem(string item) => item[0];
}

[JsonConverter(typeof(JsonKeyedValueCollectionConverter<KeyedByFaultySelector, string, string>))]
internal sealed class KeyedByFaultySelector : ReadOnlyKeyedValueCollection<string, string>
{
    internal static readonly ArgumentException Error = new("The selector refused an item.");

    protected override string GetKeyForItem(string item) => item switch
    {
        "" => throw Error,
        "null" => null!,
        _ => item[..1],
    };
}

[JsonConverter(typeof(JsonKeyedValueCollectionConverter<KeyedElements, Guid, JsonElement>))]
internal sealed class KeyedElements : ReadOnlyKeyedValueCollection<Guid, JsonElement>
{
    protected override Guid GetKeyForItem(JsonElement item) => item.GetProperty("id").GetGuid();
}

internal sealed record Basket(string Name, KeyedByFirstLetter? Fruit, Basket? Next);

internal sealed record Stall(string Name, KeyedByFirstLetter Fruit);

[JsonConverter(typeof(JsonKeyedValueCollectionConverter<Stalls, string, Stall>))]
internal sealed class Stalls : ReadOnlyKeyedValueCollection<string, Stall>
{
    protected override string GetKeyForItem(Stall item) => item.Name;
}

internal sealed record Market(Stalls Stalls, ReadOnlyValueCollection<Basket> Baskets, ValueCollection<Basket>? Mutable);

[JsonSerializable(typeof(Basket))]
[JsonSerializable(typeof(Basket[]))]
[JsonSerializable(typeof(KeyedByFaultySelector))]
[JsonSerializable(typeof(KeyedElements))]
[JsonSerializable(typeof(Market))]
[JsonSerializable(typeof(Stall))]
internal sealed partial class RepeatedKeyJsonContext : JsonSerializerContext;
