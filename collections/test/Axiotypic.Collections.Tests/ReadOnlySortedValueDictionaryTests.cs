// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Collections.Generic;

public class ReadOnlySortedValueDictionaryTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Copy_OrdersStringKeysInTheCurrentCulture(bool wrapped)
    {
        Assert.SkipUnless(CultureInfo.GetCultures(CultureTypes.SpecificCultures).Length > 1, "Needs culture data.");
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("en-US");
            IDictionary<string, int> source = wrapped ? new ReadOnlySortedValueDictionary<string, int>() : new SortedDictionary<string, int>();
            source.Add("\u00f6", 1);
            source.Add("z", 2);
            Assert.Equal(["\u00f6", "z"], source.Keys);

            CultureInfo.CurrentCulture = new CultureInfo("sv-SE");
            var copy = new ReadOnlySortedValueDictionary<string, int>(source);

            Assert.Equal(["z", "\u00f6"], copy.Keys);
            Assert.Equal(2, copy["z"]);
            Assert.Equal(1, copy["\u00f6"]);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void Copy_KeepsTheEntriesOfAnOrderedTree()
    {
        Check(null);
        Check(StringComparer.OrdinalIgnoreCase);

        static void Check(IComparer<string>? comparer)
        {
            var source = new SortedDictionary<string, int>(comparer) { ["b"] = 2, ["a"] = 1, ["c"] = 3 };
            var copy = new ReadOnlySortedValueDictionary<string, int>(source, comparer);
            var fromSequence = new ReadOnlySortedValueDictionary<string, int>(source.ToArray(), comparer);
            source.Clear();

            Assert.Equal(fromSequence, copy);
            Assert.Equal(fromSequence.Keys, copy.Keys);
            Assert.Equal(fromSequence.ContainsKey("A"), copy.ContainsKey("A"));
        }
    }

    [Fact]
    public void ObjectEquals_compares_entries()
    {
        object dictionary = new ReadOnlySortedValueDictionary<int, string>(new Dictionary<int, string> { [1] = "one" });
        object equal = new ReadOnlySortedValueDictionary<int, string>(new Dictionary<int, string> { [1] = "one" });
        object different = new ReadOnlySortedValueDictionary<int, string>(new Dictionary<int, string> { [1] = "two" });

        Assert.True(dictionary.Equals(equal));
        Assert.True(object.Equals(dictionary, equal));
        Assert.False(dictionary.Equals(different));
        Assert.False(dictionary.Equals(new Dictionary<int, string> { [1] = "one" }));
    }

    [Fact]
    public void Init_sorts_by_key()
    {
        var d1 = new ReadOnlySortedValueDictionary<int, string>(
            [
                new(3, "3"),
                new(1, "1"),
                new(2, "2"),
            ]);

        var keys = d1.Keys.ToArray();

        Assert.Equal(1, keys[0]);
        Assert.Equal(2, keys[1]);
        Assert.Equal(3, keys[2]);
    }

    [Fact]
    public void Equal_returns_true_identical_value_dictionaries()
    {
        var d1 = new ReadOnlySortedValueDictionary<int, string>(
            Enumerable.Range(0, 20).Select(i => new KeyValuePair<int, string>(i, i.ToString(CultureInfo.InvariantCulture))));

        var d2 = new ReadOnlySortedValueDictionary<int, string>(
            Enumerable.Range(0, 20).Select(i => new KeyValuePair<int, string>(i, i.ToString(CultureInfo.InvariantCulture))));

        Assert.True(d1.Equals(d2));
        Assert.True(d1 == d2);
    }

    [Fact]
    public void Equal_returns_true_reversed_value_dictionaries()
    {
        var d1 = new ReadOnlySortedValueDictionary<int, string>(
            Enumerable.Range(0, 20).Select(i => new KeyValuePair<int, string>(i, i.ToString(CultureInfo.InvariantCulture))).Reverse());

        var d2 = new ReadOnlySortedValueDictionary<int, string>(
            Enumerable.Range(0, 20).Select(i => new KeyValuePair<int, string>(i, i.ToString(CultureInfo.InvariantCulture))));

        Assert.True(d1.Equals(d2));
        Assert.True(d1 == d2);
    }

    [Fact]
    public void Equal_returns_false_different_value_dictionaries()
    {
        var d1 = new ReadOnlySortedValueDictionary<int, string>(
            Enumerable.Range(0, 20).Select(i => new KeyValuePair<int, string>(i, i.ToString(CultureInfo.InvariantCulture))));

        var d2 = new ReadOnlySortedValueDictionary<int, string>(
            Enumerable.Range(1, 20).Select(i => new KeyValuePair<int, string>(i, i.ToString(CultureInfo.InvariantCulture))));

        Assert.False(d1.Equals(d2));
        Assert.False(d1 == d2);
    }

    [Fact]
    public void Serialize_deserialize()
    {
        var d1 = new ReadOnlySortedValueDictionary<int, string>(
            Enumerable.Range(0, 20).Select(i => new KeyValuePair<int, string>(i, i.ToString(CultureInfo.InvariantCulture))));

        var json = JsonSerializer.Serialize(d1);

        var d2 = JsonSerializer.Deserialize<ReadOnlySortedValueDictionary<int, string>>(json);

        Assert.Equal(d1, d2);
    }
}
