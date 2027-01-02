// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Collections.Generic;

public class ValueDictionaryTests
{
    [Fact]
    public void ObjectEquals_compares_entries()
    {
        object dictionary = new ValueDictionary<int, string> { [1] = "one" };
        object equal = new ValueDictionary<int, string> { [1] = "one" };
        object different = new ValueDictionary<int, string> { [1] = "two" };

        Assert.True(dictionary.Equals(equal));
        Assert.True(object.Equals(dictionary, equal));
        Assert.False(dictionary.Equals(different));
        Assert.False(dictionary.Equals(new Dictionary<int, string> { [1] = "one" }));
    }

    [Fact]
    public void Equal_returns_true_identical_value_dictionaries()
    {
        var d1 = new ValueDictionary<int, string>(
            Enumerable.Range(0, 20).Select(i => new KeyValuePair<int, string>(i, i.ToString(CultureInfo.InvariantCulture))));

        var d2 = new ValueDictionary<int, string>(
            Enumerable.Range(0, 20).Select(i => new KeyValuePair<int, string>(i, i.ToString(CultureInfo.InvariantCulture))));

        Assert.True(d1.Equals(d2));
        Assert.Equal(d1, d2);
    }

    [Fact]
    public void Equal_returns_true_reversed_value_dictionaries()
    {
        var d1 = new ValueDictionary<int, string>(
            Enumerable.Range(0, 20).Select(i => new KeyValuePair<int, string>(i, i.ToString(CultureInfo.InvariantCulture))).Reverse());

        var d2 = new ValueDictionary<int, string>(
            Enumerable.Range(0, 20).Select(i => new KeyValuePair<int, string>(i, i.ToString(CultureInfo.InvariantCulture))));

        Assert.True(d1.Equals(d2));
    }

    [Fact]
    public void CreateSnapshot_CopiesEntriesAndSharesValues()
    {
        var value = new List<int> { 1 };
        var dictionary = new ValueDictionary<string, List<int>> { ["a"] = value };
        var snapshot = dictionary.CreateSnapshot();
        var edited = new ValueDictionary<string, List<int>>(snapshot) { ["b"] = [] };
        dictionary.Clear();
        value.Add(2);

        Assert.Same(value, Assert.Single(snapshot).Value);
        Assert.Equal([1, 2], snapshot["a"]);
        Assert.Equal(2, edited.CreateSnapshot().Count);
    }

    [Fact]
    public void AsReadOnly_ReturnsAnIndependentSnapshot()
    {
        var dictionary = new ValueDictionary<string, int> { ["a"] = 1 };
#pragma warning disable CS0618 // The obsolete method must still copy for callers that have not moved.
        var snapshot = dictionary.AsReadOnly();
#pragma warning restore CS0618

        dictionary["a"] = 2;
        dictionary["b"] = 3;

        Assert.Equal([KeyValuePair.Create("a", 1)], snapshot);
    }

    [Fact]
    public void ReadOnlyCopy_UsesTheSuppliedComparer()
    {
        var dictionary = new ValueDictionary<string, int> { ["a"] = 1 };

        Assert.True(new ReadOnlyValueDictionary<string, int>(dictionary.AsEnumerable(), StringComparer.OrdinalIgnoreCase).ContainsKey("A"));
        Assert.False(new ReadOnlyValueDictionary<string, int>(dictionary.AsEnumerable()).ContainsKey("A"));
    }

    [Fact]
    public void Copies_AreIndependentAndUseTheDefaultComparer()
    {
        var ignoreCase = new ReadOnlyValueDictionary<string, int>([new("a", 1)], StringComparer.OrdinalIgnoreCase);
        var original = new ValueDictionary<string, int> { ["a"] = 1 };

        Assert.All(
            [
                new ValueDictionary<string, int>(original),
                new ValueDictionary<string, int>(original.AsEnumerable()),
                new ValueDictionary<string, int>(ignoreCase),
                new ValueDictionary<string, int>(ignoreCase.AsEnumerable()),
                new ValueDictionary<string, int>(new Dictionary<string, int>(ignoreCase, StringComparer.OrdinalIgnoreCase)),
            ],
            copy =>
            {
                Assert.Equal(original, copy);
                Assert.False(copy.ContainsKey("A"));
                copy["a"] = 2;
                Assert.Equal(1, original["a"]);
                Assert.Equal(1, ignoreCase["a"]);
            });
    }

    [Fact]
    public void Serialize_deserialize()
    {
        var d1 = new ValueDictionary<int, string>(
            Enumerable.Range(0, 20).Select(i => new KeyValuePair<int, string>(i, i.ToString(CultureInfo.InvariantCulture))));

        var json = JsonSerializer.Serialize(d1);

        var d2 = JsonSerializer.Deserialize<ValueDictionary<int, string>>(json);

        Assert.True(d1.Equals(d2));
        Assert.Equal(d1, d2);
    }
}
