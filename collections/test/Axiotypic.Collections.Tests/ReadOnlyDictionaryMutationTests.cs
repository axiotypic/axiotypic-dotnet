// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

public sealed class ReadOnlyDictionaryMutationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Views_StayLiveWithoutExposingTheBackingStore(bool sorted)
    {
        var dictionary = Create(sorted);
        var keys = dictionary.Keys;
        var values = dictionary.Values;
        dictionary.Add("b", 2);

        Assert.Same(keys, ((IReadOnlyDictionary<string, int>)dictionary).Keys);
        Assert.Same(values, ((IReadOnlyDictionary<string, int>)dictionary).Values);
        CheckView(keys, "b");
        CheckView(values, 2);

        static void CheckView<T>(ICollection<T> view, T item)
        {
            Assert.True(view.IsReadOnly);
            Assert.Contains(item, view);
            _ = Assert.Throws<NotSupportedException>(() => view.Remove(item));
            _ = Assert.Throws<NotSupportedException>(() => view.Add(item));
            _ = Assert.Throws<NotSupportedException>(view.Clear);
            var collection = Assert.IsAssignableFrom<System.Collections.ICollection>(view);
            Assert.IsNotAssignableFrom<ICollection<KeyValuePair<string, int>>>(collection.SyncRoot);
            var copy = new T[3];
            collection.CopyTo(copy, 1);
            Assert.Equal(item, copy[2]);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Keys_UseTheLookupComparer(bool sorted)
    {
        KeyValuePair<string, int>[] entries = [new("a", 1)];
        IDictionary<string, int> dictionary = sorted
            ? new ReadOnlySortedValueDictionary<string, int>(entries, StringComparer.OrdinalIgnoreCase)
            : new ReadOnlyValueDictionary<string, int>(entries, StringComparer.OrdinalIgnoreCase);

        var keys = dictionary.Keys;
        var found = keys.Contains("A");
        Assert.True(found);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Remove_Throws(bool sorted)
    {
        var dictionary = Create(sorted);

        _ = Assert.Throws<NotSupportedException>(() => dictionary.Remove("a"));
        _ = Assert.Throws<NotSupportedException>(() => dictionary.Remove("missing"));
        _ = Assert.Throws<NotSupportedException>(() => dictionary.Remove("a", out _));
        _ = Assert.Throws<NotSupportedException>(() => dictionary.Remove(new KeyValuePair<string, int>("a", 1)));

        Assert.Equal(1, Assert.Single(dictionary).Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Deserializers_CanAddAndReplaceEntries(bool sorted)
    {
        var dictionary = Create(sorted);

        dictionary.Add("b", 2);
        dictionary["a"] = 3;

        Assert.Equal(["a:3", "b:2"], dictionary.Select(entry => $"{entry.Key}:{entry.Value}"));
    }

    private static IDictionary<string, int> Create(bool sorted)
    {
        KeyValuePair<string, int>[] entries = [new("a", 1)];
        return sorted
            ? new ReadOnlySortedValueDictionary<string, int>(entries, StringComparer.Ordinal)
            : new ReadOnlyValueDictionary<string, int>(entries);
    }
}
