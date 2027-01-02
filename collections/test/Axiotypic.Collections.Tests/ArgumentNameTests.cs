// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

public sealed class ArgumentNameTests
{
    [Fact]
    public void Copies_NameTheDestinationAndIndex()
    {
        Check<int>(new ListCollection<int>());
        Check<int>(new ValueList<int>());
        Check<int>(new ReadOnlyListCollection<int>());
        Check<int>(new ReadOnlyValueList<int>());
        Check<int>(new TestReadOnlyKeyedValueCollection());

        IDictionary<int, int>[] dictionaries =
        [
            new ValueDictionary<int, int>(),
            new ReadOnlyValueDictionary<int, int>(),
            new ReadOnlySortedValueDictionary<int, int>(),
        ];

        foreach (var dictionary in dictionaries)
        {
            Check(dictionary);
            if (dictionary is not ValueDictionary<int, int>)
            {
                Check(dictionary.Keys);
                Check(dictionary.Values);
            }
        }

        static void Check<T>(ICollection<T> items)
        {
            _ = Assert.Throws<ArgumentNullException>("array", () => items.CopyTo(null!, -1));
            _ = Assert.Throws<ArgumentOutOfRangeException>("arrayIndex", () => items.CopyTo([], -1));
            _ = Assert.Throws<ArgumentOutOfRangeException>("arrayIndex", () => items.CopyTo([], 1));
            items.CopyTo([], 0);
        }
    }

    [Fact]
    public void NonGenericCopies_NameTheDestinationAndIndex()
    {
        System.Collections.ICollection[] lists =
        [
            new ListCollection<int>(), new ValueList<int>(),
            new ReadOnlyListCollection<int>(), new ReadOnlyValueList<int>(),
        ];

        foreach (var list in lists)
        {
            _ = Assert.Throws<ArgumentNullException>("array", () => list.CopyTo(null!, 0));
            _ = Assert.Throws<ArgumentOutOfRangeException>("index", () => list.CopyTo(Array.Empty<int>(), -1));
            _ = Assert.Throws<ArgumentException>(() => list.CopyTo(Array.CreateInstance(typeof(int), 1, 1), 0));
        }
    }

    [Fact]
    public void IndexOf_NamesItsStartingIndex()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>("index", () => new ListCollection<int>().IndexOf(1, -1));
        _ = Assert.Throws<ArgumentOutOfRangeException>("index", () => new ReadOnlyListCollection<int>().IndexOf(1, -1));
    }

    [Fact]
    public void Factories_NameTheirOwnParameter()
    {
        _ = Assert.Throws<ArgumentNullException>("items", () => ReadOnlyListCollection.CreateRange<int>(null!));
        _ = Assert.Throws<ArgumentNullException>("items", () => ReadOnlyListCollection.CreateUnsafe<int>(null!));
        _ = Assert.Throws<ArgumentNullException>("items", () => ReadOnlyValueList.CreateRange<int>(null!));
        _ = Assert.Throws<ArgumentNullException>("items", () => ReadOnlyValueList.CreateUnsafe<int>(null!));
    }

    [Fact]
    public void ListConstructors_NameTheirOwnParameter()
    {
        _ = Assert.Throws<ArgumentNullException>("collection", () => new ListCollection<int>((IEnumerable<int>)null!));
        _ = Assert.Throws<ArgumentNullException>("list", () => new ValueList<int>(null!));
        _ = Assert.Throws<ArgumentNullException>("items", () => new ReadOnlyListCollection<int>((IEnumerable<int>)null!));
        _ = Assert.Throws<ArgumentNullException>("list", () => new ReadOnlyValueList<int>((IEnumerable<int>)null!));
    }

    [Fact]
    public void SetConstructors_NameTheirOwnParameter()
    {
        _ = Assert.Throws<ArgumentNullException>("set", () => new WrappedSet<int>((IEnumerable<int>)null!));
        _ = Assert.Throws<ArgumentNullException>("set", () => new WrappedSet<int>((ISet<int>)null!));
        _ = Assert.Throws<ArgumentNullException>("set", () => new ReadOnlyWrappedSet<int>((IEnumerable<int>)null!));
        _ = Assert.Throws<ArgumentNullException>("set", () => new ReadOnlyWrappedSet<int>((IReadOnlySet<int>)null!));
        _ = Assert.Throws<ArgumentNullException>("set", () => new ValueSet<int>((IEnumerable<int>)null!));
        _ = Assert.Throws<ArgumentNullException>("set", () => new ReadOnlyValueSet<int>((IEnumerable<int>)null!));
    }

    [Fact]
    public void DictionaryConstructors_NameTheirOwnParameter()
    {
        IEnumerable<KeyValuePair<int, int>> collection = null!;
        IDictionary<int, int> source = null!;

        _ = Assert.Throws<ArgumentNullException>("collection", () => new ValueDictionary<int, int>(collection));
        _ = Assert.Throws<ArgumentNullException>("source", () => new ValueDictionary<int, int>(source));
        _ = Assert.Throws<ArgumentNullException>("collection", () => new ReadOnlyValueDictionary<int, int>(collection));
        _ = Assert.Throws<ArgumentNullException>("source", () => new ReadOnlyValueDictionary<int, int>(source));
        _ = Assert.Throws<ArgumentNullException>("collection", () => new ReadOnlySortedValueDictionary<int, int>(collection));
        _ = Assert.Throws<ArgumentNullException>("source", () => new ReadOnlySortedValueDictionary<int, int>(source));
    }

    [Fact]
    public void Lists_NameTheirOwnRangeParameters()
    {
        Func<int, int, object>[] slices = [new ListCollection<int>([1, 2, 3]).Slice, new ReadOnlyListCollection<int>([1, 2, 3]).Slice];

        _ = Assert.Throws<ArgumentOutOfRangeException>("capacity", () => new ListCollection<int>(capacity: -1));
        Assert.All(
            slices,
            slice =>
            {
                _ = Assert.Throws<ArgumentOutOfRangeException>("start", () => slice(-1, 1));
                _ = Assert.Throws<ArgumentOutOfRangeException>("length", () => slice(0, -1));
                _ = Assert.Throws<ArgumentException>(() => slice(2, 2));
            });
    }
}
