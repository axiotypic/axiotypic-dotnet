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
