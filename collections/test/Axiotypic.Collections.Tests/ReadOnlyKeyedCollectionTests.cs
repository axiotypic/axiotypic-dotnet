// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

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

    private sealed class PrefixedStringCollection : KeyedCollection<string, string>
    {
        protected override string GetKeyForItem(string item)
        {
            var separator = item.IndexOf(':', StringComparison.Ordinal);
            return separator >= 0 ? item[..separator] : item;
        }
    }

    private sealed class NullableStringCollection : KeyedCollection<string, string?>
    {
        protected override string GetKeyForItem(string? item)
        {
            return item ?? "none";
        }
    }

    private sealed class IntNumberCollection : KeyedCollection<int, int>
    {
        protected override int GetKeyForItem(int item)
        {
            return item;
        }
    }

    private sealed record IntKeyedItem(int Key, string Label);

    private sealed class IntKeyedItemCollection : KeyedCollection<int, IntKeyedItem>
    {
        protected override int GetKeyForItem(IntKeyedItem item)
        {
            return item.Key;
        }
    }

    private static ItemCollection CreateInner()
    {
        return [new Item("a", 1), new Item("b", 2), new Item("c", 3)];
    }

    private static void AssertInnerUnchanged(ItemCollection inner)
    {
        Assert.Equal([new Item("a", 1), new Item("b", 2), new Item("c", 3)], inner);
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
        Assert.Equal("a", ro[index: 0].Key);
        Assert.Equal("c", ro[2].Key);
    }

    [Fact]
    public void Indexer_ByIndex_OutOfRange_Throws()
    {
        var ro = new ReadOnlyKeyedCollection<string, Item>(CreateInner());
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => ro[-1]);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => ro[3]);
    }

    [Fact]
    public void Indexer_ByKey_ReturnsItem()
    {
        var ro = new ReadOnlyKeyedCollection<string, Item>(CreateInner());
        Assert.Equal(2, ro["b"].Value);
        Assert.Equal(2, ro[key: "b"].Value);
    }

    [Fact]
    public void Indexer_ByKey_MissingOrNull_Throws()
    {
        var ro = new ReadOnlyKeyedCollection<string, Item>(CreateInner());
        _ = Assert.Throws<KeyNotFoundException>(() => ro["z"]);
        _ = Assert.Throws<KeyNotFoundException>(() => ro[key: "z"]);
        var error = Assert.Throws<ArgumentNullException>(() => ro[key: null!]);
        Assert.Equal("key", error.ParamName);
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
        Assert.DoesNotContain(new Item("z", 99), ro);
    }

    [Fact]
    public void ContainsKey_FindsExistingAndRejectsNull()
    {
        var ro = new ReadOnlyKeyedCollection<string, Item>(CreateInner());
        Assert.True(ro.ContainsKey("b"));
        Assert.False(ro.ContainsKey("z"));
        var error = Assert.Throws<ArgumentNullException>(() => ro.ContainsKey(null!));
        Assert.Equal("key", error.ParamName);
    }

    [Fact]
    public void TryGetValue_FindsExistingAndHandlesMissingAndNullKey()
    {
        var ro = new ReadOnlyKeyedCollection<string, Item>(CreateInner());

        Assert.True(ro.TryGetValue("b", out var found));
        Assert.Equal(2, found.Value);

        Assert.False(ro.TryGetValue("z", out var missing));
        Assert.Null(missing);

        var error = Assert.Throws<ArgumentNullException>(() => ro.TryGetValue(null!, out _));
        Assert.Equal("key", error.ParamName);
    }

    [Fact]
    public void SameTypeStringKeyAndItem_DistinguishesItemMembershipFromKeyLookup()
    {
        static bool HasItem(ReadOnlyKeyedCollection<string, string> items, string candidate)
            => items.Contains(candidate);

        var inner = new PrefixedStringCollection { "k1:v1", "k2:v2" };
        var ro = new ReadOnlyKeyedCollection<string, string>(inner);

        // Unqualified Contains checks item membership without CS0121 ambiguity.
        Assert.True(HasItem(ro, "k1:v1"));
        Assert.False(HasItem(ro, "k1"));

        // Key lookup uses ContainsKey, TryGetValue and the key indexer.
        Assert.True(ro.ContainsKey("k1"));
        Assert.False(ro.ContainsKey("k1:v1"));

        Assert.True(ro.TryGetValue("k2", out var found));
        Assert.Equal("k2:v2", found);
        Assert.Equal(5, found.Length);

        Assert.False(ro.TryGetValue("k2:v2", out var missing));
        Assert.Null(missing);

        Assert.Equal("k1:v1", ro[0]);
        Assert.Equal("k1:v1", ro[index: 0]);
        Assert.Equal("k2:v2", ro["k2"]);
        Assert.Equal("k2:v2", ro[key: "k2"]);
    }

    [Fact]
    public void IntegerKeysOutOfPositionalOrder_SeparatesPositionalAndKeyedAccess()
    {
        var numbers = new IntNumberCollection { 77, 0 };
        var numberView = new ReadOnlyKeyedCollection<int, int>(numbers);

        // KeyedCollection<int, int> looks up key 0 on [0]; the view reads position 0.
        Assert.Equal(0, numbers[0]);
        Assert.Equal(77, numberView[0]);
        Assert.Equal(77, numberView[index: 0]);
        Assert.Equal(0, numberView[index: 1]);
        Assert.Equal(0, numberView[key: 0]);
        Assert.Equal(77, numberView[key: 77]);

        Assert.True(numberView.ContainsKey(77));
        Assert.True(numberView.ContainsKey(0));
        Assert.False(numberView.ContainsKey(1));

        Assert.True(numberView.TryGetValue(0, out var foundZero));
        Assert.Equal(0, foundZero);
        Assert.True(numberView.TryGetValue(77, out var foundSeventySeven));
        Assert.Equal(77, foundSeventySeven);
        Assert.False(numberView.TryGetValue(1, out var missingNumber));
        Assert.Equal(0, missingNumber);

        _ = Assert.Throws<KeyNotFoundException>(() => numberView[key: 1]);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => numberView[index: 77]);

        var items = new IntKeyedItemCollection
        {
            new IntKeyedItem(77, "first"),
            new IntKeyedItem(0, "second"),
        };
        var itemView = new ReadOnlyKeyedCollection<int, IntKeyedItem>(items);

        Assert.Equal("second", items[0].Label);
        Assert.Equal("first", itemView[0].Label);
        Assert.Equal("first", itemView[index: 0].Label);
        Assert.Equal("second", itemView[index: 1].Label);
        Assert.Equal("second", itemView[key: 0].Label);
        Assert.Equal("first", itemView[key: 77].Label);
        Assert.True(itemView.TryGetValue(0, out var foundItem));
        Assert.Equal("second", foundItem.Label);
        Assert.False(itemView.TryGetValue(1, out var missingItem));
        Assert.Null(missingItem);
    }

    [Fact]
    public void TryGetValue_PreservesNullabilityAndHandlesNullStoredItem()
    {
        var method = typeof(ReadOnlyKeyedCollection<,>).GetMethod(nameof(ReadOnlyKeyedCollection<string, string>.TryGetValue));
        Assert.NotNull(method);
        var itemParameter = method.GetParameters()[1];
        var attribute = itemParameter.GetCustomAttribute<MaybeNullWhenAttribute>();
        Assert.NotNull(attribute);
        Assert.False(attribute.ReturnValue);

        var inner = new NullableStringCollection { null, "value" };
        var ro = new ReadOnlyKeyedCollection<string, string?>(inner);

        Assert.Contains(null, ro);
        Assert.True(ro.ContainsKey("none"));
        Assert.True(ro.TryGetValue("none", out var nullItem));
        Assert.Null(nullItem);

        Assert.True(ro.TryGetValue("value", out var present));
        Assert.Equal("value", present);

        Assert.False(ro.TryGetValue("missing", out var missing));
        Assert.Null(missing);
    }

    [Fact]
    public void LiveView_ReflectsChangesMadeThroughOwner()
    {
        var inner = CreateInner();
        var ro = new ReadOnlyKeyedCollection<string, Item>(inner);

        inner.Add(new Item("d", 4));
        Assert.Equal(4, ro.Count);
        Assert.True(ro.ContainsKey("d"));
        Assert.True(ro.TryGetValue("d", out var added));
        Assert.Equal(4, added.Value);

        _ = inner.Remove("a");
        Assert.Equal(3, ro.Count);
        Assert.False(ro.ContainsKey("a"));
        Assert.Equal("b", ro[index: 0].Key);
    }

    [Fact]
    public void PublicSurface_ExposesNoWriteOperationsAndSingleContainsOverload()
    {
        var type = typeof(ReadOnlyKeyedCollection<,>);
        var publicMethods = type.GetMethods(BindingFlags.Public | BindingFlags.Instance);

        Assert.DoesNotContain(publicMethods, m => m.Name is "Clear" or "Add" or "Remove" or "RemoveAt" or "Insert");
        var containsMethods = publicMethods.Where(m => m.Name == "Contains").ToArray();
        _ = Assert.Single(containsMethods);
        Assert.Equal(type.GetGenericArguments()[1], containsMethods[0].GetParameters()[0].ParameterType);

        var indexers = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetIndexParameters().Length > 0)
            .ToArray();
        Assert.Equal(2, indexers.Length);
        Assert.All(indexers, p =>
        {
            Assert.True(p.CanRead);
            Assert.False(p.CanWrite);
            Assert.Null(p.SetMethod);
        });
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
    public void ICollectionGenericMutators_ThrowWithoutChangingOwner()
    {
        var inner = CreateInner();
        var ro = (ICollection<Item>)new ReadOnlyKeyedCollection<string, Item>(inner);
        _ = Assert.Throws<NotSupportedException>(() => ro.Add(new Item("z", 99)));
        _ = Assert.Throws<NotSupportedException>(ro.Clear);
        _ = Assert.Throws<NotSupportedException>(() => ro.Remove(new Item("a", 1)));
        AssertInnerUnchanged(inner);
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
    public void IListGenericMutators_ThrowWithoutChangingOwner()
    {
        var inner = CreateInner();
        var ro = (IList<Item>)new ReadOnlyKeyedCollection<string, Item>(inner);
        Assert.Equal("a", ro[0].Key);
        _ = Assert.Throws<NotSupportedException>(() => ro[0] = new Item("x", 99));
        _ = Assert.Throws<NotSupportedException>(() => ro.Insert(0, new Item("z", 99)));
        _ = Assert.Throws<NotSupportedException>(() => ro.RemoveAt(0));
        _ = Assert.Throws<NotSupportedException>(() => ro.Add(new Item("z", 99)));
        _ = Assert.Throws<NotSupportedException>(ro.Clear);
        _ = Assert.Throws<NotSupportedException>(() => ro.Remove(new Item("a", 1)));
        AssertInnerUnchanged(inner);
    }

    [Fact]
    public void IList_AllowsQueriesAndRejectsAllMutationsWithoutChangingOwner()
    {
        var inner = CreateInner();
        var ro = (IList)new ReadOnlyKeyedCollection<string, Item>(inner);
        Assert.Equal(new Item("a", 1), ro[0]);
        Assert.True(ro.Contains(new Item("a", 1)));
        Assert.Equal(0, ro.IndexOf(new Item("a", 1)));
        Assert.Equal(-1, ro.IndexOf("a"));

        _ = Assert.Throws<NotSupportedException>(() => ro[0] = new Item("z", 99));
        _ = Assert.Throws<NotSupportedException>(() => ro.Add(new Item("z", 99)));
        _ = Assert.Throws<NotSupportedException>(ro.Clear);
        _ = Assert.Throws<NotSupportedException>(() => ro.Insert(0, new Item("z", 99)));
        _ = Assert.Throws<NotSupportedException>(() => ro.Remove(new Item("a", 1)));
        _ = Assert.Throws<NotSupportedException>(() => ro.RemoveAt(0));
        AssertInnerUnchanged(inner);
    }

    [Fact]
    public void ICollectionCopyTo_NonGeneric_DelegatesToInner()
    {
        var ro = (ICollection)new ReadOnlyKeyedCollection<string, Item>(CreateInner());
        var array = new Item[3];
        ro.CopyTo(array, 0);
        Assert.Equal("a", array[0].Key);
    }
}
