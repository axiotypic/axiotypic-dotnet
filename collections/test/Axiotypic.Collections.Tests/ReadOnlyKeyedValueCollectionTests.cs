// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Collections.Generic;

public class ReadOnlyKeyedValueCollectionTests
{
    [Fact]
    public void Keys_RemainLiveWithoutExposingTheBackingDictionary()
    {
        var collection = new TestReadOnlyKeyedValueCollection([1]);
        var keys = collection.Keys;
        ((ICollection<int>)collection).Add(2);

        Assert.Equal(["1", "2"], keys);
        Assert.Contains("2", keys);
        if (keys is System.Collections.ICollection view)
        {
            Assert.IsNotAssignableFrom<IDictionary<string, int>>(view.SyncRoot);
        }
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
    }

    private sealed class HexCollection(IEnumerable<int> items) : ReadOnlyKeyedValueCollection<string, int>(items)
    {
        protected override string GetKeyForItem(int item) => item.ToString("X", CultureInfo.InvariantCulture);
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
    public void Serialize_deserialize()
    {
        var c1 = new TestReadOnlyKeyedValueCollection(Enumerable.Range(0, 20));
        var json = JsonSerializer.Serialize(c1);
        var c2 = JsonSerializer.Deserialize<TestReadOnlyKeyedValueCollection>(json);
        Assert.Equal(c1, c2);
    }

}

internal sealed class TestReadOnlyKeyedValueCollection : ReadOnlyKeyedValueCollection<string, int>
{
    public TestReadOnlyKeyedValueCollection()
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
