// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Collections.Generic;

public class RepeatedKeyTests
{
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
    public void Json_keeps_the_last_value_in_a_dictionary_and_is_rejected_by_a_keyed_collection()
    {
        const string Json = """{"a":1,"a":2}""";

        Assert.Equal(2, JsonSerializer.Deserialize<ValueDictionary<string, int>>(Json)!["a"]);
        Assert.Equal(2, JsonSerializer.Deserialize<ReadOnlyValueDictionary<string, int>>(Json)!["a"]);
        Assert.Equal(2, JsonSerializer.Deserialize<ReadOnlySortedValueDictionary<string, int>>(Json)!["a"]);
        _ = Assert.Throws<ArgumentException>(() => JsonSerializer.Deserialize<KeyedByFirstLetter>("""["apple","avocado"]"""));
    }

    [JsonConverter(typeof(JsonKeyedValueCollectionConverter<KeyedByFirstLetter, char, string>))]
    private sealed class KeyedByFirstLetter : ReadOnlyKeyedValueCollection<char, string>
    {
        public KeyedByFirstLetter()
        {
        }

        public KeyedByFirstLetter(IEnumerable<string> items) : base(items)
        {
        }

        protected override char GetKeyForItem(string item) => item[0];
    }
}
