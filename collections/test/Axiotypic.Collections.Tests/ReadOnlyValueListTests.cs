// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Collections.ObjectModel;
using System.Text.Json;

namespace Axiotypic.Collections.Generic;

public class ReadOnlyValueListTests
{
    [Fact]
    public void NonGenericCurrent_ThrowsUnlessPositionedOnAnItem()
    {
        ReadOnlyValueList<int> collection = [0];
        var enumerator = ((IEnumerable)collection).GetEnumerator();

        _ = Assert.Throws<InvalidOperationException>(() => enumerator.Current);
        Assert.True(enumerator.MoveNext());
        Assert.Equal(0, enumerator.Current);
        Assert.False(enumerator.MoveNext());
        _ = Assert.Throws<InvalidOperationException>(() => enumerator.Current);
    }

    [Fact]
    public void CreateRange_CopiesMutableItems()
    {
        var source = new List<int> { 1 };
        var list = ReadOnlyListCollection.CreateRange(source);
        var copy = ReadOnlyValueList.CreateRange(source);
        source.Clear();

        Assert.Equal([1], list.ToArray());
        Assert.Equal([1], copy.AsSpan().ToArray());
    }

    [Fact]
    public void CreateRange_CannotMutateSharedEmpty()
    {
        ICollection<Guid> copy = ReadOnlyValueList.CreateRange(ReadOnlyValueList<Guid>.Empty);
        _ = Assert.Throws<NotSupportedException>(() => copy.Add(Guid.Empty));
        Assert.Empty(ReadOnlyValueList<Guid>.Empty);
    }

    [Fact]
    public void Constructor_CopiesTheSource()
    {
        int[] array = [1, 2, 3];
        List<int> list = [1, 2, 3];
        ListCollection<int> collection = [1, 2, 3];
        var fromArray = new ReadOnlyValueList<int>(array);
        var fromList = new ReadOnlyValueList<int>(list);
        var fromCollection = new ReadOnlyValueList<int>(collection);
        array[0] = 9;
        list[0] = 9;
        collection[0] = 9;

        Assert.Equal([1, 2, 3], fromArray);
        Assert.Equal([1, 2, 3], fromList);
        Assert.Equal([1, 2, 3], fromCollection);
        Assert.Equal([1, 2, 3], new ReadOnlyValueList<int>(new ReadOnlyListCollection<int>([1, 2, 3])));
        Assert.Equal([1, 2, 3], new ReadOnlyValueList<int>(new ReadOnlyCollection<int>([1, 2, 3])));
        Assert.Equal([1, 2, 3], new ReadOnlyValueList<int>(new Collection<int> { 1, 2, 3 }));
        Assert.Equal([1], new ReadOnlyValueList<int>(new HashSet<int> { 1 }));
    }

    [Fact]
    public void Spread_CopiesTheSourceAndReturnsEmptyForNoItems()
    {
        int[] array = [1, 2, 3];
        ReadOnlyValueList<int> copy = [.. array];
        array[0] = 9;

        Assert.Equal([1, 2, 3], copy);
        array = [];
        copy = [.. array];
        Assert.Same(ReadOnlyValueList<int>.Empty, copy);
    }

    [Fact]
    public void BackingStoreCtor_RequiresAStoreAndNoCopy()
    {
        _ = Assert.Throws<ArgumentNullException>("items", () => new BackedCollection(null!, noCopy: true));
        _ = Assert.Throws<ArgumentException>("noCopy", () => new BackedCollection([], noCopy: false));
    }

    private sealed class BackedCollection(List<int> items, bool noCopy) : ReadOnlyValueList<int>(items, noCopy);

    [Fact]
    public void Equal_returns_true_identical_value_collections()
    {
        var c1 = new ReadOnlyValueList<int>(Enumerable.Range(0, 20));
        var c2 = new ReadOnlyValueList<int>(Enumerable.Range(0, 20));

        Assert.Equal(c1, c2);
    }

    [Fact]
    public void Equal_returns_false_nonidentical_value_collections()
    {
        var c1 = new ReadOnlyValueList<int>(Enumerable.Range(0, 20));
        var c2 = new ReadOnlyValueList<int>(Enumerable.Range(2, 20));

        Assert.NotEqual(c1, c2);
    }

    [Fact]
    public void Serialize_deserialize()
    {
        var c1 = new ReadOnlyValueList<int>(Enumerable.Range(0, 20));
        var json = JsonSerializer.Serialize(c1);
        var c2 = JsonSerializer.Deserialize<ReadOnlyValueList<int>>(json);
        Assert.Equal(c1, c2);
    }

    [Fact]
    public void CreateRange_WithIEnumerable_ShouldCreate()
    {
        IEnumerable<int> enumerable = [0, 1];

        var collection = ReadOnlyValueList.CreateRange(enumerable);

        Assert.Equal(2, collection.Count);
        Assert.Equal(0, collection[0]);
        Assert.Equal(1, collection[1]);
    }

    [Fact]
    public void CreateRange_WithRovc_ShouldCreate()
    {
        ReadOnlyValueList<int> initial = [3, 2];

        var collection = ReadOnlyValueList.CreateRange(initial);

        Assert.Equal(2, initial.Count);
        Assert.Equal(2, collection.Count);
        Assert.Equal(3, collection[0]);
        Assert.Equal(2, collection[1]);
    }

    [Fact]
    public void Create_WithSpan_ShouldCreate()
    {
        var collection = ReadOnlyValueList.Create(stackalloc int[] { 0, 2 });

        Assert.Equal(0, collection[0]);
        Assert.Equal(2, collection[1]);
        Assert.Equal(2, collection.Count);
    }

    [Fact]
    public void Create_WithCollectionLiteral_ShouldCreate()
    {
        ReadOnlyValueList<int> collection = [0, 1];

        Assert.Equal(0, collection[0]);
        Assert.Equal(1, collection[1]);
        Assert.Equal(2, collection.Count);
    }

    [Fact]
    public void Foreach_ShouldIterate()
    {
        const int lower = 0;
        const int upper = 10;
        ReadOnlyValueList<int> collection = [.. Enumerable.Range(lower, upper)];

        var acc = 0;

        foreach (var item in collection)
        {
            acc += item;
        }

        var expected = Enumerable.Range(lower, upper).Sum();
        Assert.Equal(expected, acc);
        Assert.Equal(expected, collection.Sum());
    }

    [Fact]
    public void IEnumerable_Sum()
    {
        const int lower = 0;
        const int upper = 10;
        ReadOnlyValueList<int> collection = [.. Enumerable.Range(lower, upper)];

        var sum = collection.Sum();

        Assert.Equal(Enumerable.Range(lower, upper).Sum(), sum);
    }

    [Fact]
    public void GetEnumerator_ShouldReturnStructEnumerator()
    {
        ReadOnlyValueList<int> collection = [0, 1, 2];

        using var enumerator = collection.GetEnumerator();

        _ = Assert.IsType<ReadOnlyValueList<int>.Enumerator>(enumerator);
    }

    [Fact]
    public void GetEnumerator_IEnumerable_ShouldReturnStructEnumerator()
    {
        ReadOnlyValueList<int> collection = [0, 1, 2];

        var enumerator = ((IEnumerable)collection).GetEnumerator();

        _ = Assert.IsType<ReadOnlyValueList<int>.Enumerator>(enumerator);
    }

    [Fact]
    public void GetEnumerator_IEnumerableT_ShouldReturnStructEnumerator()
    {
        ReadOnlyValueList<int> collection = [0, 1, 2];

        using var enumerator = ((IEnumerable<int>)collection).GetEnumerator();

        _ = Assert.IsType<ReadOnlyValueList<int>.Enumerator>(enumerator);
    }

    [Fact]
    public void Reset_ShouldThrowNotSupported()
    {
        ReadOnlyValueList<int> collection = [0, 1, 2];
        using var enumerator = collection.GetEnumerator();

        void Act() => ((IEnumerator)enumerator).Reset();

        _ = Assert.Throws<NotSupportedException>(Act);
    }
}
