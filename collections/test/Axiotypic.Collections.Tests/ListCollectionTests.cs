// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using Axiotypic.Testing;

namespace Axiotypic.Collections.Generic;

public class ListCollectionTests
{
    [Fact]
    public void NonGenericList_UsesBackingListTypeAndNullChecks()
    {
        IList list = new ListCollection<string?>();
        Assert.Equal(0, list.Add(null));
        list.Insert(0, "first");
        list.Remove(1);
        Assert.True(list.Contains(null));
        Assert.Equal(1, list.IndexOf(null));
        IList snapshot = ReadOnlyListCollection.CreateRange((IEnumerable<string?>)list);
        IList values = ReadOnlyValueList.CreateRange((IEnumerable<string?>)list);
        Assert.True(snapshot.Contains(null));
        Assert.Equal(1, values.IndexOf(null));
        list.Remove(null);
        Assert.Single(list);
        _ = Assert.Throws<ArgumentException>(() => list[0] = 42);
    }

    [Fact]
    public void NonGenericCopyTo_CanBoxValueTypes()
    {
        ICollection list = new ListCollection<int> { 1, 2 };
        var array = new object?[3];
        list.CopyTo(array, 1);
        Assert.Equal([null, 1, 2], array);
    }

    [Fact]
    public void CreateFromArray()
    {
        int[] items = [1, 2, 3, 4, 5, 6];
        var collection = new ListCollection<int>(items);
        Assert.Equal(6, collection.Count);
    }

    [Fact]
    public void CreateFromInitializer()
    {
        ListCollection<int> collection = [1, 2, 3, 4, 5, 6];
        Assert.Equal(6, collection.Count);
    }

    [Fact]
    public void IndexerGet()
    {
        ListCollection<int> collection = [1, 2, 3, 4, 5, 6];
        Assert.Equal(1, collection[0]);
        Assert.Equal(2, collection[1]);
        Assert.Equal(3, collection[2]);
        Assert.Equal(4, collection[3]);
        Assert.Equal(5, collection[4]);
        Assert.Equal(6, collection[5]);
    }

    [Fact]
    public void CreateSnapshot_CopiesTheListAndSharesItems()
    {
        var item = new List<int> { 1 };
        ListCollection<List<int>> list = [item];
        var snapshot = list.CreateSnapshot();
        list.Clear();
        item.Add(2);

        Assert.Same(item, Assert.Single(snapshot));
        Assert.Equal([1, 2], snapshot[0]);
    }

    [Fact]
    public void AsReadOnly_ReturnsAnIndependentSnapshot()
    {
        ListCollection<int> collection = [1, 2, 3];
#pragma warning disable CS0618 // The obsolete method must still copy for callers that have not moved.
        var snapshot = collection.AsReadOnly();
#pragma warning restore CS0618

        collection[0] = 5;
        collection.Clear();

        Assert.Equal([1, 2, 3], snapshot);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void InsertRange_OfTheSameItems_InsertsACopyOfThem(int index)
    {
        int[] original = [1, 2, 3];
        int[] expected = [.. original[..index], .. original, .. original[index..]];

        ListCollection<int> collection = [.. original];
        collection.InsertRange(index, collection);

        List<int> shared = [.. original];
        var first = new WrappedList(shared);
        first.InsertRange(index, new WrappedList(shared));

        Assert.Equal(expected, collection);
        Assert.Equal(expected, first);
    }

    [Fact]
    public void AddRange_OfTheSameItems_AppendsACopyOfThem()
    {
        ListCollection<int> collection = [1, 2, 3];
        collection.AddRange(collection);

        List<int> shared = [1, 2, 3];
        var first = new WrappedList(shared);
        first.AddRange(new WrappedList(shared));

        Assert.Equal([1, 2, 3, 1, 2, 3], collection);
        Assert.Equal([1, 2, 3, 1, 2, 3], first);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public void CapacityConstructor_ReservesRoomForAnEmptyList(int capacity)
    {
        var list = new ListCollection<int>(capacity: capacity);

        Assert.Empty(list);
        Assert.Equal(capacity, list.EnsureCapacity(0));
    }

    [Fact]
    public void Contains_UsesTheDefaultComparerForNull()
    {
        var list = new ListCollection<string?>(["a", null]);

        Assert.True(list.Contains("a", null));
        Assert.False(list.Contains("A", null));
        Assert.True(list.Contains(null, null));
        Assert.False(list.Contains("A", EqualityComparer<string?>.Default));
        Assert.True(list.Contains("A", StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void WrappingConstructor_SharesTheListAndACastCopiesIt()
    {
        List<int> items = [1, 2];
        var wrapped = new WrappedList(items);
        var copied = new CopiedList(items);

        items.Add(3);
        wrapped.Add(4);
        copied.Add(5);

        Assert.Equal([1, 2, 3, 4], items);
        Assert.Equal([1, 2, 3, 4], wrapped);
        Assert.Equal([1, 2, 5], copied);
        _ = Assert.Throws<ArgumentNullException>("collection", () => new WrappedList(null!));
    }

    private sealed class WrappedList(List<int> items) : ListCollection<int>(items);

    private sealed class CopiedList(List<int> items) : ListCollection<int>((IEnumerable<int>)items);

    private sealed class WrappedValues(List<int> items) : ReadOnlyValueList<int>(items, CollectionOwnership.Transfer);

    [Fact]
    public void InsertRange_HandlesAValueCollectionOverTheSameList()
    {
        var shared = new List<int>(4) { 1, 2, 3, 4 };
        var list = new WrappedList(shared);

        list.InsertRange(1, new WrappedValues(shared));

        Assert.Equal([1, 1, 2, 3, 4, 2, 3, 4], list);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(16)]
    public void InsertRange_ReadsTheOriginalItemsOfALiveView(int capacity)
    {
        var list = new ListCollection<int>(capacity) { 1, 2, 3, 4 };

        list.InsertRange(1, new System.Collections.ObjectModel.ReadOnlyCollection<int>(list));

        Assert.Equal([1, 1, 2, 3, 4, 2, 3, 4], list);
    }

    [Fact]
    public void InsertRange_PreservesBothPartsOfTheListForEveryPosition()
    {
        string[] original = ["a", "b", "c", "d", "e"];
        string[] values = ["f", "g", "h", "i", "j", "k", "l"];
        for (var length = 0; length <= values.Length; length++)
        {
            var view = Array.AsReadOnly(values[..length]);
            for (var index = 0; index <= original.Length; index++)
            {
                var list = new ListCollection<string>(original);
                list.InsertRange(index, view);
                Assert.Equal([.. original[..index], .. view, .. original[index..]], list);
            }
        }
    }

    [Fact]
    public void InsertRange_OfALiveViewUsesTheReservedCapacity()
    {
        var list = new ListCollection<int>(2048);
        list.AddRange(Enumerable.Range(0, 1024).ToArray());
        var view = new System.Collections.ObjectModel.ReadOnlyCollection<int>(list);
        var allocated = AllocationCounter.Allocated(() =>
        {
            list.InsertRange(100, view);
            list.RemoveRange(100, 1024);
            return list;
        });

        Assert.Equal(0, allocated);
        list.InsertRange(100, view);
        Assert.Equal(2048, list.Count);
        Assert.Equal(0, list[100]);
        Assert.Equal(100, list[1124]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RangeMethods_ReuseStorageForAnIterator(bool append)
    {
        var list = new ListCollection<int>(2051) { -1, -2 };
        // Create the iterator before each measurement so only the range method's allocations count.
        var allocated = AllocationCounter.Allocated(Items, source =>
        {
            if (append)
            {
                list.AddRange(source);
            }
            else
            {
                list.InsertRange(1, source);
            }

            list.RemoveRange(append ? 2 : 1, 2049);
            return list;
        });

        Assert.Equal(0, allocated);
        Assert.Equal([-1, -2], list);

        static IEnumerable<int> Items()
        {
            for (var i = 0; i < 2049; i++)
            {
                yield return i;
            }
        }
    }

    [Fact]
    public void RangeMethods_ReadAQueryBeforeChangingItsSource()
    {
        ListCollection<int> list = [1, 2, 3, 4];
        list.InsertRange(1, list.Take(3));
        Assert.Equal([1, 1, 2, 3, 2, 3, 4], list);

        list.AddRange(list.Where(item => item > 2));
        Assert.Equal([1, 1, 2, 3, 2, 3, 4, 3, 3, 4], list);
    }

    [Fact]
    public void InsertRange_KeepsTheOriginalListVisibleAsTheBufferGrows()
    {
        var source = Enumerable.Range(0, 4097).ToArray();
        var list = new ListCollection<int>(source);
        list.InsertRange(1, Items());

        Assert.Equal([0, .. source, .. source[1..]], list);

        IEnumerable<int> Items()
        {
            foreach (var value in list)
            {
                yield return value;
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedEnumeration_LeavesTheListUnchanged(bool append)
    {
        ListCollection<int> list = [1, 2, 3];

        if (append)
        {
            _ = Assert.Throws<FormatException>(() => list.AddRange(Items()));
        }
        else
        {
            _ = Assert.Throws<ArgumentOutOfRangeException>("index", () => list.InsertRange(4, Items()));
            _ = Assert.Throws<FormatException>(() => list.InsertRange(1, Items()));
        }

        Assert.Equal([1, 2, 3], list);

        static IEnumerable<int> Items()
        {
            yield return 4;
            throw new FormatException();
        }
    }

    [Fact]
    public void InsertRange_MatchesTheEnumeratedItemsForEachListType()
    {
        int[] items = [2, 3];
        IEnumerable<int>[] sources =
        [
            items, new List<int>(items), new ListCollection<int>(items), new ValueList<int>(items),
            new ReadOnlyListCollection<int>(items), new ReadOnlyValueList<int>(items),
        ];

        foreach (var source in sources)
        {
            ListCollection<int> list = [1, 4];
            list.InsertRange(1, source);
            Assert.Equal([1, 2, 3, 4], list);
        }
    }

    [Fact]
    public void InsertRange_And_AddRange_KeepTheOrderOfTheirItems()
    {
        ListCollection<int> collection = [1, 5];

        collection.InsertRange(1, [2, 3]);
        collection.InsertRange(3, Enumerable.Range(4, 1));
        collection.AddRange([6, 7]);

        Assert.Equal([1, 2, 3, 4, 5, 6, 7], collection);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => collection.InsertRange(8, [8]));
        _ = Assert.Throws<ArgumentNullException>(() => collection.InsertRange(0, null!));
        _ = Assert.Throws<ArgumentNullException>(() => collection.AddRange(null!));
    }

    [Fact]
    public void Slice_CopiesTheRange()
    {
        ListCollection<int> collection = [1, 2, 3, 4];

        var slice = collection[1..3];
        slice[0] = 9;

        Assert.Equal([9, 3], slice);
        Assert.Equal([1, 2, 3, 4], collection);
        Assert.Empty(collection.Slice(4, 0));
        _ = Assert.ThrowsAny<ArgumentException>(() => collection.Slice(3, 2));
    }

    [Fact]
    public void Sort_OrdersAllItemsOrARange()
    {
        ListCollection<int> collection = [3, 1, 2];
        collection.Sort();
        Assert.Equal([1, 2, 3], collection);

        collection.Sort((x, y) => y.CompareTo(x));
        Assert.Equal([3, 2, 1], collection);

        collection.Sort(1, 2, null);
        Assert.Equal([3, 1, 2], collection);

        ListCollection<string> words = ["b", "A", "a"];
        words.Sort(StringComparer.Ordinal);
        Assert.Equal(["A", "a", "b"], words);
    }

    [Fact]
    public void Reverse_ReversesAllItemsOrARange()
    {
        ListCollection<int> collection = [1, 2, 3, 4];

        collection.Reverse();
        Assert.Equal([4, 3, 2, 1], collection);

        collection.Reverse(1, 2);
        Assert.Equal([4, 2, 3, 1], collection);
    }

    [Fact]
    public void Find_ReturnsMatchesAndTheirIndexes()
    {
        ListCollection<int> collection = [1, 4, 5, 4, 1];

        Assert.Equal(4, collection.Find(i => i > 1));
        Assert.Equal(0, collection.Find(i => i > 9));
        Assert.Equal([4, 5, 4], collection.FindAll(i => i > 1));

        Assert.Equal(1, collection.FindIndex(i => i == 4));
        Assert.Equal(3, collection.FindIndex(2, i => i == 4));
        Assert.Equal(-1, collection.FindIndex(2, 1, i => i == 4));

        Assert.Equal(3, collection.FindLastIndex(i => i == 4));
        Assert.Equal(1, collection.FindLastIndex(2, i => i == 4));
        Assert.Equal(-1, collection.FindLastIndex(2, 1, i => i == 4));
    }

    [Fact]
    public void BinarySearch_ReturnsTheIndexOrTheComplementOfTheNextOne()
    {
        ListCollection<int> collection = [1, 3, 5, 7];

        Assert.Equal(2, collection.BinarySearch(5));
        Assert.Equal(~2, collection.BinarySearch(4));
        Assert.Equal(~4, collection.BinarySearch(9));
        Assert.Equal(~2, collection.BinarySearch(0, 2, 5, null));

        ListCollection<string> words = ["a", "B"];
        Assert.Equal(1, words.BinarySearch("b", StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void RemoveRange_RemovesAllItemsInRange()
    {
        ListCollection<int> collection = [1, 2, 3, 4, 5];

        collection.RemoveRange(1, 3);

        Assert.Equal([1, 5], collection);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void RemoveRange_EmptyRangeDoesNotChangeCollection(int index)
    {
        ListCollection<int> collection = [1, 2, 3];

        collection.RemoveRange(index, 0);

        Assert.Equal([1, 2, 3], collection);
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(0, -1)]
    [InlineData(2, 2)]
    public void RemoveRange_InvalidRangeDoesNotChangeCollection(int index, int count)
    {
        ListCollection<int> collection = [1, 2, 3];

        _ = Assert.ThrowsAny<ArgumentException>(() => collection.RemoveRange(index, count));

        Assert.Equal([1, 2, 3], collection);
    }

    [Fact]
    public void ToString_Int32()
    {
        ListCollection<int> collection = [1, 2, 3, 4, 5, 6, 7, 8];
        Assert.Equal("[1,2,3,4,5,6,7,8]", collection.ToString());
    }

    [Fact]
    public void ToString_Guid()
    {
        ListCollection<Guid> collection = [.. Enumerable.Range(1, 100).Select(i => Guid.NewGuid())];
        var expected = $"[\"{string.Join("\",\"", collection.Select(i => i.ToString()))}\"]";
        Assert.Equal(expected, collection.ToString());
    }
}
