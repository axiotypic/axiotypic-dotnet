// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Collections.ObjectModel;

namespace Axiotypic.Collections.Generic;

public class ReadOnlyKeyedCollectionTests
{
    private sealed record Item(string Key, int Value);

    private sealed class ItemCollection : KeyedCollection<string, Item>
    {
        protected override string GetKeyForItem(Item item)
        {
            return item.Key;
        }
    }

    private static ItemCollection CreateInner()
    {
        return [new Item("a", 1), new Item("b", 2), new Item("c", 3)];
    }

    [Fact]
    public void Ctor_NullCollection_Throws()
    {
        _ = Assert.Throws<ArgumentNullException>(
            () => new ReadOnlyKeyedCollection<string, Item>(null!));
    }

    [Fact]
    public void Indexer_ByIndex_ReturnsItem()
    {
        var ro = new ReadOnlyKeyedCollection<string, Item>(CreateInner());
        Assert.Equal("a", ro[0].Key);
        Assert.Equal("c", ro[2].Key);
    }

    [Fact]
    public void Indexer_ByIndex_NegativeIndex_Throws()
    {
        var ro = new ReadOnlyKeyedCollection<string, Item>(CreateInner());
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => ro[-1]);
    }

    [Fact]
    public void Indexer_ByKey_ReturnsItem()
    {
        var ro = new ReadOnlyKeyedCollection<string, Item>(CreateInner());
        Assert.Equal(2, ro["b"].Value);
    }

    [Fact]
    public void Indexer_SetByIndex_Throws()
    {
        var ro = new ReadOnlyKeyedCollection<string, Item>(CreateInner());
        _ = Assert.Throws<NotSupportedException>(() => ro[0] = new Item("x", 99));
    }

    [Fact]
    public void Indexer_SetByKey_Throws()
    {
        var ro = new ReadOnlyKeyedCollection<string, Item>(CreateInner());
        _ = Assert.Throws<NotSupportedException>(() => ro["a"] = new Item("a", 99));
    }

    [Fact]
    public void Count_ReflectsInner()
    {
        var ro = new ReadOnlyKeyedCollection<string, Item>(CreateInner());
        Assert.Equal(3, ro.Count);
    }

    [Fact]
    public void Contains_Item_FindsExisting()
    {
        var inner = CreateInner();
        var ro = new ReadOnlyKeyedCollection<string, Item>(inner);
        Assert.Contains(inner[0], ro);
    }

    [Fact]
    public void Contains_Key_FindsExisting()
    {
        var ro = new ReadOnlyKeyedCollection<string, Item>(CreateInner());
        Assert.True(ro.Contains("b"));
        Assert.False(ro.Contains("z"));
    }

    [Fact]
    public void IndexOf_FindsItem()
    {
        var inner = CreateInner();
        var ro = new ReadOnlyKeyedCollection<string, Item>(inner);
        Assert.Equal(1, ro.IndexOf(inner[1]));
    }

    [Fact]
    public void GetEnumerator_Generic_IteratesAll()
    {
        var ro = new ReadOnlyKeyedCollection<string, Item>(CreateInner());
        var keys = new List<string>();
        foreach (var item in ro)
        {
            keys.Add(item.Key);
        }

        Assert.Equal(["a", "b", "c"], keys);
    }

    [Fact]
    public void GetEnumerator_NonGeneric_IteratesAll()
    {
        var ro = new ReadOnlyKeyedCollection<string, Item>(CreateInner());
        var count = 0;
        foreach (var _ in (IEnumerable)ro)
        {
            count++;
        }

        Assert.Equal(3, count);
    }

    [Fact]
    public void IsFixedSize_AndIsReadOnly_AreTrue()
    {
        var ro = new ReadOnlyKeyedCollection<string, Item>(CreateInner());
        Assert.True(ro.IsFixedSize);
        Assert.True(ro.IsReadOnly);
    }

    [Fact]
    public void SyncRoot_DelegatesToInner()
    {
        var inner = CreateInner();
        var ro = new ReadOnlyKeyedCollection<string, Item>(inner);
        Assert.Same(((ICollection)inner).SyncRoot, ro.SyncRoot);
        Assert.Equal(((ICollection)inner).IsSynchronized, ro.IsSynchronized);
    }

    [Fact]
    public void ICollectionGenericMutators_Throw()
    {
        var ro = (ICollection<Item>)new ReadOnlyKeyedCollection<string, Item>(CreateInner());
        _ = Assert.Throws<NotSupportedException>(() => ro.Add(new Item("z", 99)));
        _ = Assert.Throws<NotSupportedException>(ro.Clear);
        _ = Assert.Throws<NotSupportedException>(() => ro.Remove(new Item("a", 1)));
    }

    [Fact]
    public void ICollectionGenericCopyTo_DelegatesToInner()
    {
        var ro = (ICollection<Item>)new ReadOnlyKeyedCollection<string, Item>(CreateInner());
        var array = new Item[3];
        ro.CopyTo(array, 0);
        Assert.Equal("a", array[0].Key);
    }

    [Fact]
    public void IListMutators_Throw()
    {
        var ro = (IList<Item>)new ReadOnlyKeyedCollection<string, Item>(CreateInner());
        _ = Assert.Throws<NotSupportedException>(() => ro.Insert(0, new Item("z", 99)));
        _ = Assert.Throws<NotSupportedException>(() => ro.RemoveAt(0));
    }

    [Fact]
    public void IList_Indexer_GetReturnsItem_SetThrows()
    {
        var ro = (IList)new ReadOnlyKeyedCollection<string, Item>(CreateInner());
        Assert.NotNull(ro[0]);
        _ = Assert.Throws<NotSupportedException>(() => ro[0] = new Item("z", 99));
    }

    [Fact]
    public void IList_AllowsQueriesAndRejectsMutation()
    {
        var ro = (IList)new ReadOnlyKeyedCollection<string, Item>(CreateInner());
        _ = Assert.Throws<NotSupportedException>(() => ro.Add(new Item("z", 99)));
        Assert.True(ro.Contains(new Item("a", 1)));
        Assert.Equal(0, ro.IndexOf(new Item("a", 1)));
        Assert.Equal(-1, ro.IndexOf("a"));
        _ = Assert.Throws<NotSupportedException>(ro.Clear);
        _ = Assert.Throws<NotSupportedException>(() => ro.Insert(0, new Item("z", 99)));
        _ = Assert.Throws<NotSupportedException>(() => ro.Remove(new Item("a", 1)));
        _ = Assert.Throws<NotSupportedException>(() => ro.RemoveAt(0));
    }

    [Fact]
    public void ICollectionCopyTo_NonGeneric_DelegatesToInner()
    {
        var ro = (ICollection)new ReadOnlyKeyedCollection<string, Item>(CreateInner());
        var array = new Item[3];
        ro.CopyTo(array, 0);
        Assert.Equal("a", array[0].Key);
    }

    [Fact]
    public void Clear_ThrowsAndPreservesInner()
    {
        var inner = CreateInner();
        var ro = new ReadOnlyKeyedCollection<string, Item>(inner);
        _ = Assert.Throws<NotSupportedException>(ro.Clear);
        Assert.Equal(3, inner.Count);
    }
}
