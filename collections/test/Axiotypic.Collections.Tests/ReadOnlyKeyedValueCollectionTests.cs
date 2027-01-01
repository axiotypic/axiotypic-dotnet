// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Collections.Generic;

public class ReadOnlyKeyedValueCollectionTests
{
    [Fact]
    public void Keys_DoNotExposeTheBackingDictionary()
    {
        var collection = new TestReadOnlyKeyedValueCollection([1, 2]);
        var keys = collection.Keys;
        _ = Assert.Throws<NotSupportedException>(() => ((ICollection<string>)keys).Add("3"));

        Assert.Equal(["1", "2"], keys);
        Assert.Contains("2", keys);
        var view = Assert.IsAssignableFrom<System.Collections.ICollection>(keys);
        Assert.IsNotAssignableFrom<IDictionary<string, int>>(view.SyncRoot);
        Assert.False(view.IsSynchronized);
        object[] copy = new object[2];
        view.CopyTo(copy, 0);
        Assert.Equal(["1", "2"], copy);
    }

    [Fact]
    public void Copy_OfSameType_PreservesKeysBeforeSelectorIsInitialized()
    {
        var original = JsonSerializer.Deserialize<ConfiguredCollection>("[12]")!;
        var copy = new ConfiguredCollection(original);

        Assert.Equal(12, copy["C"]);
        Assert.Contains(12, copy);
    }

    [JsonConverter(typeof(JsonKeyedValueCollectionConverter<ConfiguredCollection, string, int>))]
    private sealed class ConfiguredCollection : ReadOnlyKeyedValueCollection<string, int>
    {
        private readonly Func<int, string> _selector;

        public ConfiguredCollection() => _selector = value => value.ToString("X", CultureInfo.InvariantCulture);

        public ConfiguredCollection(ConfiguredCollection source) : base(source) => _selector = source._selector;

        protected override string GetKeyForItem(int item) => _selector(item);
    }

    [Fact]
    public void Copy_UsesTheDestinationKeySelector()
    {
        var source = new TestReadOnlyKeyedValueCollection([12, 15]);
        var copy = new HexCollection(source);

        Assert.Equal(12, copy["C"]);
        Assert.True(copy.ContainsKey("F"));
        Assert.False(copy.ContainsKey("12"));
        Assert.Contains(15, copy);
        Assert.True(source.Equals(copy));
        Assert.Equal(source.GetHashCode(), copy.GetHashCode());
    }

    private sealed class HexCollection(IEnumerable<int> items) : ReadOnlyKeyedValueCollection<string, int>(items)
    {
        protected override string GetKeyForItem(int item) => item.ToString("X", CultureInfo.InvariantCulture);
    }

    [Fact]
    public void KeySelector_GivesTheIndexAndMembershipTheSameKeys()
    {
        var items = new PrefixedCollection([1], "id-");

        Assert.Equal(["id-1"], items.Keys);
        Assert.Equal([1], items);
        Assert.True(IsMember(items, 1));
        Assert.False(IsMember(items, 2));
        Assert.True(items.ContainsKey("id-1"));
        Assert.False(items.ContainsKey("1"));
        Assert.Equal(1, items["id-1"]);
        Assert.True(items.TryGetValue("id-1", out var found));
        Assert.Equal(1, found);
    }

    [Fact]
    public void KeySelector_DerivesNewKeysForACopyOfTheSameType()
    {
        var source = new PrefixedCollection([1, 2], "id-");
        var copy = new PrefixedCollection(source, "x-");

        Assert.Equal(["x-1", "x-2"], copy.Keys);
        Assert.True(IsMember(copy, 1));
        Assert.Equal(["id-1", "id-2"], source.Keys);
        Assert.True(IsMember(source, 1));
        Assert.True(source.Equals(copy));
    }

    [Fact]
    public void Copy_OfSameTypeWithoutASelector_KeepsTheKeysAndTheirSelector()
    {
        var source = new PrefixedCollection([1, 2], "id-");
        var copy = new PrefixedCollection(source);
        var copyOfCopy = new PrefixedCollection(copy);

        Assert.All([copy, copyOfCopy], kept =>
        {
            Assert.Equal(["id-1", "id-2"], kept.Keys);
            Assert.True(IsMember(kept, 2));
            Assert.Equal(2, kept["id-2"]);
        });
    }

    [Fact]
    public void KeySelector_AppliesToACopyOfADistinctSubclass()
    {
        var source = new PrefixedCollection([12], "id-");
        var plain = new HexCollection(source);
        var prefixed = new PrefixedCollection(plain, "x-");

        Assert.Equal(["C"], plain.Keys);
        Assert.True(IsMember(plain, 12));
        Assert.Equal(["x-12"], prefixed.Keys);
        Assert.True(IsMember(prefixed, 12));
    }

    [Fact]
    public void KeySelector_AppliesToItemsReadFromJson()
    {
        var items = JsonSerializer.Deserialize<PrefixedCollection>(JsonSerializer.Serialize(new PrefixedCollection([1, 2], "id-")))!;
        var copy = JsonSerializer.Deserialize<PrefixedCollection>(JsonSerializer.Serialize(items))!;

        Assert.All([items, copy], read =>
        {
            Assert.Equal(["json-1", "json-2"], read.Keys);
            Assert.True(IsMember(read, 2));
            Assert.Equal(2, read["json-2"]);
        });
        _ = Assert.Throws<ArgumentException>(() => JsonSerializer.Deserialize<PrefixedCollection>("[1,1]"));
    }

    [Fact]
    public void KeySelector_RejectsRepeatedKeysAndNullArguments()
    {
        _ = Assert.Throws<ArgumentException>(() => new PrefixedCollection([1, 1], "id-"));
        _ = Assert.Throws<ArgumentNullException>("items", () => new SelectedCollection(null!, item => item!));
        _ = Assert.Throws<ArgumentNullException>("keySelector", () => new SelectedCollection([], null!));
    }

    [Fact]
    public void KeySelector_ReplacesGetKeyForItemInACopyAndInJson()
    {
        var copy = new SelectedCollection(new SelectedCollection(["a"], item => "id-" + item));
        Assert.Equal(["id-a"], copy.Keys);
        Assert.True(IsMember(copy, "a"));

        var read = JsonSerializer.Deserialize<SelectedCollection>("""["a"]""")!;
        Assert.Equal(["json-a"], read.Keys);
        Assert.True(IsMember(read, "a"));
    }

    [Fact]
    public void KeySelector_AcceptsNullableItems()
    {
        var items = new SelectedCollection([null, "a"], item => item ?? "none");
        Assert.Null(items["none"]);
        Assert.True(IsMember(items, null));
        Assert.True(IsMember(items, "a"));

        // A search for null must not call a selector that refuses null.
        Assert.False(IsMember(new SelectedCollection(["a"], item => item!.ToUpperInvariant()), null));
    }

    [Fact]
    public void KeySelector_ThatReturnsNullIsTheArgumentAtFault()
    {
        _ = Assert.Throws<ArgumentNullException>("keySelector", () => new SelectedCollection(["a", null], item => item!));
    }

    [Fact]
    public void Contains_ComparesTheItemAndNotOnlyItsKey()
    {
        var items = new SelectedCollection(["apple"], item => item![..1]);

        Assert.True(items.ContainsKey("a"));
        Assert.True(IsMember(items, "apple"));
        Assert.False(IsMember(items, "avocado"));
    }

    // The README tells a class that derives from a migrated one to expect this.
    [Fact]
    public void KeySelector_TakesPrecedenceOverAFurtherOverride()
    {
        var items = new LoudCollection([1]);

        Assert.Equal(["m1"], items.Keys);
        Assert.True(IsMember(items, 1));
    }

    private class MarkedCollection(IEnumerable<int> items) : ReadOnlyKeyedValueCollection<string, int>(items, item => Key("m", item))
    {
        protected override string GetKeyForItem(int item) => Key("m", item);

        protected static string Key(string prefix, int item) => prefix + item.ToString(CultureInfo.InvariantCulture);
    }

    private sealed class LoudCollection(IEnumerable<int> items) : MarkedCollection(items)
    {
        protected override string GetKeyForItem(int item) => Key("LOUD", item);
    }

    // Assert.Contains also searches the enumerated items, which hides a wrong key. Call the method itself.
    private static bool IsMember<TValue>(ReadOnlyKeyedValueCollection<string, TValue> items, TValue item) => items.Contains(item);

    [JsonConverter(typeof(JsonKeyedValueCollectionConverter<PrefixedCollection, string, int>))]
    private sealed class PrefixedCollection : ReadOnlyKeyedValueCollection<string, int>
    {
        private readonly string _prefix;

        public PrefixedCollection() : this([], "json-")
        {
        }

        public PrefixedCollection(IEnumerable<int> items, string prefix) : base(items, item => Key(prefix, item)) => _prefix = prefix;

        public PrefixedCollection(PrefixedCollection source) : base(source) => _prefix = source._prefix;

        protected override string GetKeyForItem(int item) => Key(_prefix, item);

        private static string Key(string prefix, int item) => prefix + item.ToString(CultureInfo.InvariantCulture);
    }

    // The selector alone decides the keys, so the base class must never ask for this one.
    [JsonConverter(typeof(JsonKeyedValueCollectionConverter<SelectedCollection, string, string?>))]
    private sealed class SelectedCollection : ReadOnlyKeyedValueCollection<string, string?>
    {
        public SelectedCollection() : base([], item => "json-" + item)
        {
        }

        public SelectedCollection(IEnumerable<string?> items, Func<string?, string> keySelector) : base(items, keySelector)
        {
        }

        public SelectedCollection(SelectedCollection source) : base(source)
        {
        }

        protected override string GetKeyForItem(string? item) => throw new InvalidOperationException("Not used.");
    }

    [Fact]
    public void Contains_FindsNullOnlyWhenItIsStored()
    {
        // Assert.Contains also searches the enumerated items, so test the results of the method itself.
        var stored = new NullableCollection([null, "a"], "none").Contains(null);
        var missing = new NullableCollection(["a"], "none").Contains(null);
        var refused = new NullableCollection(["a"], null).Contains(null);

        Assert.True(stored);
        Assert.False(missing);
        Assert.False(refused);
    }

    private sealed class NullableCollection(IEnumerable<string?> items, string? keyOfNull)
        : ReadOnlyKeyedValueCollection<string, string?>(items)
    {
        protected override string GetKeyForItem(string? item) => item ?? keyOfNull ?? throw new ArgumentNullException(nameof(item));
    }

    [Fact]
    public void Equal_returns_true_identical_value_collections()
    {
        var c1 = new TestReadOnlyKeyedValueCollection(Enumerable.Range(0, 20));
        var c2 = new TestReadOnlyKeyedValueCollection(Enumerable.Range(0, 20));

        Assert.Equal(c1, c2);
    }

    [Fact]
    public void Equal_returns_false_nonidentical_value_collections()
    {
        var c1 = new TestReadOnlyKeyedValueCollection(Enumerable.Range(0, 20));
        var c2 = new TestReadOnlyKeyedValueCollection(Enumerable.Range(2, 20));

        Assert.NotEqual(c1, c2);
    }

    [Fact]
    public void Equality_ComparesValuesInTheOrderTheyWereAdded()
    {
        var first = new TestReadOnlyKeyedValueCollection([3, 1, 2]);
        var same = new TestReadOnlyKeyedValueCollection(first);

        Assert.Equal([3, 1, 2], first.ToArray());
        Assert.True(first.Equals(same));
        Assert.Equal(first.GetHashCode(), same.GetHashCode());
        Assert.True(first.Equals(first));
        Assert.False(first.Equals(new TestReadOnlyKeyedValueCollection([1, 2, 3])));
        Assert.False(first.Equals(new TestReadOnlyKeyedValueCollection([3, 1])));
    }

    // Neither the values nor their keys, as text, are in ascending or descending order.
    private static readonly int[] s_unordered = [30, 4, 100, 2, 11, 7, 25, 1, 9, 200, 3, 18, 6];

    public static TheoryData<string> WaysToBuild => ["sequence", "query", "copy", "copy from another type", "JSON", "JSON round trip"];

    [Theory]
    [MemberData(nameof(WaysToBuild))]
    public void Order_IsThatOfTheOriginalSequence(string way)
    {
        var original = new TestReadOnlyKeyedValueCollection(s_unordered);
        var collection = way switch
        {
            "sequence" => original,
            "query" => new(s_unordered.Where(item => item > 0)),
            "copy" => new(original),
            "copy from another type" => new(new HexCollection(s_unordered)),
            "JSON" => JsonSerializer.Deserialize<TestReadOnlyKeyedValueCollection>("[30,4,100,2,11,7,25,1,9,200,3,18,6]")!,
            _ => JsonSerializer.Deserialize<TestReadOnlyKeyedValueCollection>(JsonSerializer.Serialize(original))!,
        };
        string[] keys = ["30", "4", "100", "2", "11", "7", "25", "1", "9", "200", "3", "18", "6"];
        var copiedValues = new int[s_unordered.Length + 2];
        collection.CopyTo(copiedValues, 1);
        var copiedKeys = new string[keys.Length];
        ((ICollection<string>)collection.Keys).CopyTo(copiedKeys, 0);

        // Cast<int>() would return the collection itself and so use the generic enumerator.
        var nonGeneric = new List<int>();
        foreach (int item in (System.Collections.IEnumerable)collection)
        {
            nonGeneric.Add(item);
        }

        Assert.Equal(s_unordered, collection.AsEnumerable());
        Assert.Equal(s_unordered, nonGeneric);
        Assert.Equal([0, .. s_unordered, 0], copiedValues);
        Assert.Equal(keys, collection.Keys);
        Assert.Equal(keys, copiedKeys);
        Assert.Equal("[30,4,100,2,11,7,25,1,9,200,3,18,6]", JsonSerializer.Serialize(collection));
        Assert.True(original.Equals(collection));
        Assert.Equal(original.GetHashCode(), collection.GetHashCode());
        Assert.All(s_unordered, item => Assert.Equal(item, collection[item.ToString(CultureInfo.InvariantCulture)]));
    }

    [Fact]
    public void Equality_DependsOnTheOrderOfTheValuesAndNotOnTheirKeys()
    {
        var decimalKeys = new TestReadOnlyKeyedValueCollection(s_unordered);
        var hexKeys = new HexCollection(s_unordered);
        int[] swapped = [.. s_unordered];
        (swapped[0], swapped[^1]) = (swapped[^1], swapped[0]);

        Assert.NotEqual(decimalKeys.Keys, hexKeys.Keys);
        Assert.True(decimalKeys.Equals(hexKeys));
        Assert.True(hexKeys.Equals(decimalKeys));
        Assert.True(decimalKeys == hexKeys);
        Assert.Equal(decimalKeys.GetHashCode(), hexKeys.GetHashCode());
        Assert.False(decimalKeys.Equals(new TestReadOnlyKeyedValueCollection(swapped)));
        Assert.True(decimalKeys != new TestReadOnlyKeyedValueCollection(swapped));
        Assert.False(hexKeys.Equals(new HexCollection(s_unordered.AsEnumerable().Reverse())));
    }

    [Fact]
    public void Serialize_deserialize()
    {
        var c1 = new TestReadOnlyKeyedValueCollection(Enumerable.Range(0, 20));
        var json = JsonSerializer.Serialize(c1);
        var c2 = JsonSerializer.Deserialize<TestReadOnlyKeyedValueCollection>(json);
        Assert.Equal(c1, c2);
    }

}

[JsonConverter(typeof(JsonKeyedValueCollectionConverter<TestReadOnlyKeyedValueCollection, string, int>))]
internal sealed class TestReadOnlyKeyedValueCollection : ReadOnlyKeyedValueCollection<string, int>
{
    public TestReadOnlyKeyedValueCollection()
    {
    }

    public TestReadOnlyKeyedValueCollection(bool isReadOnly) : base(isReadOnly)
    {
    }

    public TestReadOnlyKeyedValueCollection(IEnumerable<int> list) : base(list)
    {
    }

    protected override string GetKeyForItem(int item)
    {
        return item.ToString(CultureInfo.InvariantCulture);
    }
}
