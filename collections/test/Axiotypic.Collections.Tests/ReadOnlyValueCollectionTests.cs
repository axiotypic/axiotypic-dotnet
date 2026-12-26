// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Collections.ObjectModel;
using System.Text.Json;

namespace Axiotypic.Collections.Generic;

public class ReadOnlyValueCollectionTests
{
    [Fact]
    public void NonGenericCurrent_ThrowsUnlessPositionedOnAnItem()
    {
        ReadOnlyValueCollection<int> collection = [0];
        var enumerator = ((IEnumerable)collection).GetEnumerator();

        _ = Assert.Throws<InvalidOperationException>(() => enumerator.Current);
        Assert.True(enumerator.MoveNext());
        Assert.Equal(0, enumerator.Current);
        Assert.False(enumerator.MoveNext());
        _ = Assert.Throws<InvalidOperationException>(() => enumerator.Current);
    }

    [Fact]
    public void CreateRange_IsolatesChangesThroughSerializationInterfaces()
    {
        ICollection<int> source = new ReadOnlyValueCollection<int>([1]);
        var list = ReadOnlyListCollection.CreateRange(source);
        var copy = ReadOnlyValueCollection.CreateRange(source);
        source.Clear();

        Assert.Equal([1], list.ToArray());
        Assert.Equal([1], copy.AsSpan().ToArray());
    }

    [Fact]
    public void CreateRange_CannotMutateSharedEmpty()
    {
        ICollection<Guid> copy = ReadOnlyValueCollection.CreateRange(ReadOnlyValueCollection<Guid>.Empty);
        copy.Add(Guid.Empty);
        Assert.Empty(ReadOnlyValueCollection<Guid>.Empty);
    }

    [Fact]
    public void ExplicitConversion_CopiesTheSource()
    {
        int[] array = [1, 2, 3];
        var list = new ListCollection<int>(array);
        var fromArray = (ReadOnlyValueCollection<int>)array;
        var fromList = (ReadOnlyValueCollection<int>)list;
        array[0] = 9;
        list[0] = 9;

        Assert.Equal([1, 2, 3], fromArray);
        Assert.Equal([1, 2, 3], fromList);
        Assert.Equal([1, 2, 3], (ReadOnlyValueCollection<int>)new ReadOnlyListCollection<int>([1, 2, 3]));
        Assert.Equal([1, 2, 3], (ReadOnlyValueCollection<int>)new ReadOnlyCollection<int>([1, 2, 3]));
        Assert.Equal([1, 2, 3], (ReadOnlyValueCollection<int>)new Collection<int> { 1, 2, 3 });
        Assert.Equal([1], (ReadOnlyValueCollection<int>)new HashSet<int> { 1 });
    }

    [Fact]
    public void ExplicitConversion_ReturnsEmptyForNoItemsAndRejectsNull()
    {
        Assert.Same(ReadOnlyValueCollection<int>.Empty, (ReadOnlyValueCollection<int>)Array.Empty<int>());
        _ = Assert.Throws<ArgumentNullException>(() => (ReadOnlyValueCollection<int>)(int[])null!);
    }

    [Fact]
    public void BackingStoreCtor_RequiresAStoreAndNoCopy()
    {
        _ = Assert.Throws<ArgumentNullException>("items", () => new BackedCollection(null!, noCopy: true));
        _ = Assert.Throws<ArgumentException>("noCopy", () => new BackedCollection([], noCopy: false));
    }

    private sealed class BackedCollection(List<int> items, bool noCopy) : ReadOnlyValueCollection<int>(items, noCopy);

    [Fact]
    public void Equal_returns_true_identical_value_collections()
    {
        var c1 = new ReadOnlyValueCollection<int>(Enumerable.Range(0, 20));
        var c2 = new ReadOnlyValueCollection<int>(Enumerable.Range(0, 20));

        Assert.Equal(c1, c2);
    }

    [Fact]
    public void Equal_returns_false_nonidentical_value_collections()
    {
        var c1 = new ReadOnlyValueCollection<int>(Enumerable.Range(0, 20));
        var c2 = new ReadOnlyValueCollection<int>(Enumerable.Range(2, 20));

        Assert.NotEqual(c1, c2);
    }

    [Fact]
    public void Serialize_deserialize()
    {
        var c1 = new ReadOnlyValueCollection<int>(Enumerable.Range(0, 20));
        var json = JsonSerializer.Serialize(c1);
        var c2 = JsonSerializer.Deserialize<ReadOnlyValueCollection<int>>(json);
        Assert.Equal(c1, c2);
    }

    [Fact]
    public void CreateRange_WithIEnumerable_ShouldCreate()
    {
        // Arrange
        IEnumerable<int> enumerable = [0, 1];

        // Act
        var collection = ReadOnlyValueCollection.CreateRange(enumerable);

        // Assert
        Assert.Equal(2, collection.Count);
        Assert.Equal(0, collection[0]);
        Assert.Equal(1, collection[1]);
    }

    [Fact]
    public void CreateRange_WithRovc_ShouldCreate()
    {
        // Arrange
        ReadOnlyValueCollection<int> initial = [3, 2];

        // Act
        var collection = ReadOnlyValueCollection.CreateRange(initial);

        // Assert
        Assert.Equal(2, initial.Count);
        Assert.Equal(2, collection.Count);
        Assert.Equal(3, collection[0]);
        Assert.Equal(2, collection[1]);
    }

    [Fact]
    public void Create_WithSpan_ShouldCreate()
    {
        // Act
        var collection = ReadOnlyValueCollection.Create(stackalloc int[] { 0, 2 });

        // Assert
        Assert.Equal(0, collection[0]);
        Assert.Equal(2, collection[1]);
        Assert.Equal(2, collection.Count);
    }

    [Fact]
    public void Create_WithCollectionLiteral_ShouldCreate()
    {
        // Act
        ReadOnlyValueCollection<int> collection = [0, 1];

        // Assert
        Assert.Equal(0, collection[0]);
        Assert.Equal(1, collection[1]);
        Assert.Equal(2, collection.Count);
    }

    [Fact]
    public void Foreach_ShouldIterate()
    {
        // Arrange
        const int lower = 0;
        const int upper = 10;
        ReadOnlyValueCollection<int> collection = [.. Enumerable.Range(lower, upper)];

        // Act
        var acc = 0;

        foreach (var item in collection)
        {
            acc += item;
        }

        // Assert
        var expected = Enumerable.Range(lower, upper).Sum();
        Assert.Equal(expected, acc);
        Assert.Equal(expected, collection.Sum());
    }

    [Fact]
    public void IEnumerable_Sum()
    {
        // Arrange
        const int lower = 0;
        const int upper = 10;
        ReadOnlyValueCollection<int> collection = [.. Enumerable.Range(lower, upper)];

        // Act
        var sum = collection.Sum();

        // Assert
        Assert.Equal(Enumerable.Range(lower, upper).Sum(), sum);
    }

    [Fact]
    public void GetEnumerator_ShouldReturnStructEnumerator()
    {
        // Arrange
        ReadOnlyValueCollection<int> collection = [0, 1, 2];

        // Act
        using var enumerator = collection.GetEnumerator();

        // Assert
        _ = Assert.IsType<ReadOnlyValueCollection<int>.Enumerator>(enumerator);
    }

    [Fact]
    public void GetEnumerator_IEnumerable_ShouldReturnStructEnumerator()
    {
        // Arrange
        ReadOnlyValueCollection<int> collection = [0, 1, 2];

        // Act
        var enumerator = ((IEnumerable)collection).GetEnumerator();

        // Assert
        _ = Assert.IsType<ReadOnlyValueCollection<int>.Enumerator>(enumerator);
    }

    [Fact]
    public void GetEnumerator_IEnumerableT_ShouldReturnStructEnumerator()
    {
        // Arrange
        ReadOnlyValueCollection<int> collection = [0, 1, 2];

        // Act
        using var enumerator = ((IEnumerable<int>)collection).GetEnumerator();

        // Assert
        _ = Assert.IsType<ReadOnlyValueCollection<int>.Enumerator>(enumerator);
    }

    [Fact]
    public void Reset_ShouldThrowNotSupported()
    {
        // Arrange
        ReadOnlyValueCollection<int> collection = [0, 1, 2];
        using var enumerator = collection.GetEnumerator();

        // Act
        void Act() => ((IEnumerator)enumerator).Reset();

        // Assert
        _ = Assert.Throws<NotSupportedException>(Act);
    }
}
