// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;

namespace Axiotypic.Collections.Generic;

public sealed class EmptyCollectionTests
{
    [Fact]
    public void EmptyDictionaryViews_DoNotExposeMutableStorageThroughSyncRoot()
    {
        CheckViews(ReadOnlyValueDictionary<string, int>.Empty);
        CheckViews(ReadOnlySortedValueDictionary<string, int>.Empty);

        static void CheckViews(IDictionary<string, int> dictionary)
        {
            var readOnly = (IReadOnlyDictionary<string, int>)dictionary;
            CheckView(dictionary.Keys);
            CheckView(dictionary.Values);
            CheckView(readOnly.Keys);
            CheckView(readOnly.Values);
        }

        static void CheckView(IEnumerable view)
        {
            Assert.Empty(view);
            if (view is ICollection collection)
            {
                Assert.IsNotAssignableFrom<ICollection<KeyValuePair<string, int>>>(collection.SyncRoot);
            }
        }
    }

    [Fact]
    public void SyncRoot_DoesNotExposeMutableListStorage()
    {
        Assert.IsNotAssignableFrom<List<int>>(((ICollection)ReadOnlyListCollection<int>.Empty).SyncRoot);
        Assert.IsNotAssignableFrom<List<int>>(((ICollection)ReadOnlyValueCollection<int>.Empty).SyncRoot);
    }

    [Fact]
    public void ReadOnlyLists_RejectChangesThroughTheirInterfaces()
    {
        CheckList(ReadOnlyListCollection<int>.Empty, []);
        CheckList(ReadOnlyValueCollection<int>.Empty, []);
        CheckList(new ReadOnlyListCollection<int>([1, 2]), [1, 2]);
        CheckList(new ReadOnlyValueCollection<int>([1, 2]), [1, 2]);

        static void CheckList(IList list, int[] expected)
        {
            var collection = (ICollection<int>)list;
            Assert.True(collection.IsReadOnly);
            _ = Assert.Throws<NotSupportedException>(() => collection.Add(3));
            _ = Assert.Throws<NotSupportedException>(collection.Clear);
            _ = Assert.Throws<NotSupportedException>(() => collection.Remove(1));

            Assert.True(list.IsReadOnly);
            Assert.True(list.IsFixedSize);
            _ = Assert.Throws<NotSupportedException>(() => list[0] = 3);
            _ = Assert.Throws<NotSupportedException>(() => list.Add(3));
            _ = Assert.Throws<NotSupportedException>(list.Clear);
            _ = Assert.Throws<NotSupportedException>(() => list.Insert(0, 3));
            _ = Assert.Throws<NotSupportedException>(() => list.Remove(1));
            _ = Assert.Throws<NotSupportedException>(() => list.RemoveAt(0));
            Assert.Equal(expected, collection);
        }
    }

    [Fact]
    public void EmptyCollectionExpressions_ReturnTheSharedInstanceOnlyForReadOnlyListsAndSets()
    {
        ReadOnlyListCollection<int> list = [];
        ReadOnlyValueCollection<int> valueList = [];
        ReadOnlyWrappedSet<int> set = [];
        ReadOnlyValueSet<int> valueSet = [];
        Assert.Same(ReadOnlyListCollection<int>.Empty, list);
        Assert.Same(ReadOnlyValueCollection<int>.Empty, valueList);
        Assert.Same(ReadOnlyWrappedSet<int>.Empty, set);
        Assert.Same(ReadOnlyValueSet<int>.Empty, valueSet);

        ReadOnlyValueDictionary<int, int> dictionary = [];
        ReadOnlySortedValueDictionary<int, int> sortedDictionary = [];
        Assert.NotSame(ReadOnlyValueDictionary<int, int>.Empty, dictionary);
        Assert.NotSame(ReadOnlySortedValueDictionary<int, int>.Empty, sortedDictionary);
    }

    [Fact]
    public void EmptyMutableCollections_AreNewAndWritable()
    {
        CheckCollection<ListCollection<int>>(static () => [], 1);
        CheckCollection<ListCollection<int>>(static () => new(), 1);
        CheckCollection<ValueCollection<int>>(static () => [], 1);
        CheckCollection<ValueCollection<int>>(static () => new(), 1);
        CheckCollection<Set<int>>(static () => [], 1);
        CheckCollection<Set<int>>(static () => new(), 1);
        CheckCollection<ValueSet<int>>(static () => [], 1);
        CheckCollection<ValueSet<int>>(static () => new(), 1);
        CheckCollection<ValueDictionary<int, int>>(static () => [], new KeyValuePair<int, int>(1, 2));
        CheckCollection<ValueDictionary<int, int>>(static () => new(), new KeyValuePair<int, int>(1, 2));

        static void CheckCollection<TCollection>(Func<TCollection> create, object item)
            where TCollection : class, IEnumerable
        {
            var changed = create();
            var other = create();
            Assert.NotSame(changed, other);
            if (item is int number)
            {
                Add((ICollection<int>)changed, number);
            }
            else
            {
                Add((ICollection<KeyValuePair<int, int>>)changed, (KeyValuePair<int, int>)item);
            }

            Assert.Equal(item, Assert.Single(changed));
            Assert.Empty(other);
            Assert.Empty(create());
        }

        static void Add<T>(ICollection<T> collection, T item)
        {
            Assert.False(collection.IsReadOnly);
            collection.Add(item);
        }
    }

    [Fact]
    public void ReadOnlyWrappedSet_HasNoInterfaceThatCouldChangeIt()
    {
        Assert.IsNotAssignableFrom<ICollection<int>>(ReadOnlyWrappedSet<int>.Empty);
        Assert.IsNotAssignableFrom<IList>(ReadOnlyWrappedSet<int>.Empty);
    }

    [Fact]
    public void EmptyCollections_AreImmutableAndThrowNotSupportedException()
    {
        Assert.True(((ICollection<int>)ReadOnlyValueCollection<int>.Empty).IsReadOnly);
        _ = Assert.Throws<NotSupportedException>(() => ((ICollection<int>)ReadOnlyValueCollection<int>.Empty).Add(1));
        _ = Assert.Throws<NotSupportedException>(((ICollection<int>)ReadOnlyValueCollection<int>.Empty).Clear);

        Assert.True(((ICollection<KeyValuePair<string, int>>)ReadOnlyValueDictionary<string, int>.Empty).IsReadOnly);
        _ = Assert.Throws<NotSupportedException>(() => ((IDictionary<string, int>)ReadOnlyValueDictionary<string, int>.Empty).Add("a", 1));
        _ = Assert.Throws<NotSupportedException>(() => ((IDictionary<string, int>)ReadOnlyValueDictionary<string, int>.Empty)["a"] = 1);
        _ = Assert.Throws<NotSupportedException>(((ICollection<KeyValuePair<string, int>>)ReadOnlyValueDictionary<string, int>.Empty).Clear);

        Assert.True(((ICollection<KeyValuePair<string, int>>)ReadOnlySortedValueDictionary<string, int>.Empty).IsReadOnly);
        _ = Assert.Throws<NotSupportedException>(() => ((IDictionary<string, int>)ReadOnlySortedValueDictionary<string, int>.Empty).Add("a", 1));
        _ = Assert.Throws<NotSupportedException>(((ICollection<KeyValuePair<string, int>>)ReadOnlySortedValueDictionary<string, int>.Empty).Clear);

        Assert.True(((ICollection<int>)ReadOnlyValueSet<int>.Empty).IsReadOnly);
        _ = Assert.Throws<NotSupportedException>(() => ((ICollection<int>)ReadOnlyValueSet<int>.Empty).Add(1));
        _ = Assert.Throws<NotSupportedException>(() => ((ISet<int>)ReadOnlyValueSet<int>.Empty).Add(1));
        _ = Assert.Throws<NotSupportedException>(((ICollection<int>)ReadOnlyValueSet<int>.Empty).Clear);
    }
}
