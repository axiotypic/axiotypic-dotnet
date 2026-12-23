// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

public sealed class ArgumentNameTests
{
    [Fact]
    public void Factories_NameTheirOwnParameter()
    {
        _ = Assert.Throws<ArgumentNullException>("items", () => ReadOnlyListCollection.CreateRange<int>(null!));
        _ = Assert.Throws<ArgumentNullException>("items", () => ReadOnlyListCollection.CreateUnsafe<int>(null!));
        _ = Assert.Throws<ArgumentNullException>("items", () => ReadOnlyValueCollection.CreateRange<int>(null!));
        _ = Assert.Throws<ArgumentNullException>("items", () => ReadOnlyValueCollection.CreateUnsafe<int>(null!));
    }

    [Fact]
    public void ListConstructors_NameTheirOwnParameter()
    {
        _ = Assert.Throws<ArgumentNullException>("collection", () => new ListCollection<int>((IEnumerable<int>)null!));
        _ = Assert.Throws<ArgumentNullException>("list", () => new ValueCollection<int>(null!));
        _ = Assert.Throws<ArgumentNullException>("items", () => new ReadOnlyListCollection<int>((IEnumerable<int>)null!));
        _ = Assert.Throws<ArgumentNullException>("list", () => new ReadOnlyValueCollection<int>((IEnumerable<int>)null!));
    }

    [Fact]
    public void SetConstructors_NameTheirOwnParameter()
    {
        _ = Assert.Throws<ArgumentNullException>("set", () => new Set<int>((IEnumerable<int>)null!));
        _ = Assert.Throws<ArgumentNullException>("set", () => new Set<int>((ISet<int>)null!));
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
    public void DictionaryOperators_NameTheirOwnParameter()
    {
        KeyValuePair<int, int>[] array = null!;
        ListCollection<KeyValuePair<int, int>> list = null!;
        System.Collections.ObjectModel.Collection<KeyValuePair<int, int>> collection = null!;
        Dictionary<int, int> dictionary = null!;

        _ = Assert.Throws<ArgumentNullException>("value", () => (ReadOnlyValueDictionary<int, int>)array);
        _ = Assert.Throws<ArgumentNullException>("value", () => (ReadOnlyValueDictionary<int, int>)list);
        _ = Assert.Throws<ArgumentNullException>("value", () => (ReadOnlyValueDictionary<int, int>)collection);
        _ = Assert.Throws<ArgumentNullException>("value", () => (ReadOnlyValueDictionary<int, int>)dictionary);
        _ = Assert.Throws<ArgumentNullException>("value", () => (ReadOnlySortedValueDictionary<int, int>)array);
        _ = Assert.Throws<ArgumentNullException>("value", () => (ReadOnlySortedValueDictionary<int, int>)list);
        _ = Assert.Throws<ArgumentNullException>("value", () => (ReadOnlySortedValueDictionary<int, int>)collection);
        _ = Assert.Throws<ArgumentNullException>("value", () => (ReadOnlySortedValueDictionary<int, int>)dictionary);
    }

    [Fact]
    public void Lists_NameTheirOwnRangeParameters()
    {
        Func<int, int, object>[] slices = [new ListCollection<int>([1, 2, 3]).Slice, new ReadOnlyListCollection<int>([1, 2, 3]).Slice];

        _ = Assert.Throws<ArgumentOutOfRangeException>("count", () => new ListCollection<int>(-1));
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
