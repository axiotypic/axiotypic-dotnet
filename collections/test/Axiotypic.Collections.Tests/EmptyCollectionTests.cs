// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;

namespace Axiotypic.Collections.Generic;

public sealed class EmptyCollectionTests
{
    [Fact]
    public void EmptyDictionaryViews_DoNotExposeMutableStorageThroughSyncRoot()
    {
        CheckViews(ValueDictionary<string, int>.Empty);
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
        CheckList(new ReadOnlyListCollection<int>([1, 2]));
        CheckList(new ReadOnlyValueCollection<int>([1, 2]));

        ICollection<int> collection = new ReadOnlyListCollection<int>([1, 2]);
        Assert.True(collection.IsReadOnly);
        _ = Assert.Throws<NotSupportedException>(() => collection.Add(3));
        _ = Assert.Throws<NotSupportedException>(collection.Clear);
        _ = Assert.Throws<NotSupportedException>(() => collection.Remove(1));
        Assert.Equal([1, 2], collection);

        static void CheckList(IList list)
        {
            Assert.True(list.IsReadOnly);
            _ = Assert.Throws<NotSupportedException>(() => list[0] = 3);
            _ = Assert.Throws<NotSupportedException>(() => list.Add(3));
            _ = Assert.Throws<NotSupportedException>(list.Clear);
            _ = Assert.Throws<NotSupportedException>(() => list.Insert(0, 3));
            _ = Assert.Throws<NotSupportedException>(() => list.Remove(1));
            _ = Assert.Throws<NotSupportedException>(() => list.RemoveAt(0));
            Assert.Equal([1, 2], list.Cast<int>());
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
        ListCollection<int> mutableList = [];
        ValueCollection<int> mutableValueList = [];
        ValueSet<int> mutableValueSet = [];
        ValueDictionary<int, int> mutableDictionary = [];
        Assert.NotSame(ReadOnlyValueDictionary<int, int>.Empty, dictionary);
        Assert.NotSame(ReadOnlySortedValueDictionary<int, int>.Empty, sortedDictionary);
        Assert.NotSame(ListCollection<int>.Empty, mutableList);
        Assert.NotSame(ValueCollection<int>.Empty, mutableValueList);
        Assert.NotSame(ValueSet<int>.Empty, mutableValueSet);
        Assert.NotSame(ValueDictionary<int, int>.Empty, mutableDictionary);
    }

    [Fact]
    public void EmptyCollections_AreImmutableAndThrowNotSupportedException()
    {
        Assert.True(ListCollection<int>.Empty.IsReadOnly);
        Assert.True(((IList)ListCollection<int>.Empty).IsFixedSize);
        _ = Assert.Throws<NotSupportedException>(() => ListCollection<int>.Empty.Add(1));
        _ = Assert.Throws<NotSupportedException>(ListCollection<int>.Empty.Clear);

        Assert.True(ValueCollection<int>.Empty.IsReadOnly);
        _ = Assert.Throws<NotSupportedException>(() => ValueCollection<int>.Empty.Add(1));

        Assert.True(ValueDictionary<string, int>.Empty.IsReadOnly);
        _ = Assert.Throws<NotSupportedException>(() => ValueDictionary<string, int>.Empty.Add("a", 1));
        _ = Assert.Throws<NotSupportedException>(() => ValueDictionary<string, int>.Empty["a"] = 1);
        _ = Assert.Throws<NotSupportedException>(ValueDictionary<string, int>.Empty.Clear);
        _ = Assert.Throws<NotSupportedException>(() => ValueDictionary<string, int>.Empty.Remove("a"));

        Assert.True(((ICollection<int>)ValueSet<int>.Empty).IsReadOnly);
        _ = Assert.Throws<NotSupportedException>(() => ValueSet<int>.Empty.Add(1));
        _ = Assert.Throws<NotSupportedException>(ValueSet<int>.Empty.Clear);
        _ = Assert.Throws<NotSupportedException>(() => ValueSet<int>.Empty.UnionWith([1]));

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
