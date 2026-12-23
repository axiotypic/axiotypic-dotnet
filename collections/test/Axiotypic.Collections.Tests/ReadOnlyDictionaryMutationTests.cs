// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

public sealed class ReadOnlyDictionaryMutationTests
{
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
