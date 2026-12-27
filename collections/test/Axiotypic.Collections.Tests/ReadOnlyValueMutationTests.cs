// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.Collections.Generic;

public sealed class ReadOnlyValueMutationTests
{
    [Fact]
    public void GeneratedMetadataReadsExistingJson()
    {
        var context = ValueCollectionJsonContext.Default;
        Check("[1,2]", context.ReadOnlyValueCollectionInt32);
        Check("[1,2]", context.TestReadOnlyKeyedValueCollection);
        Check("""{"a":1}""", context.ReadOnlyValueDictionaryStringInt32);
        Check("""{"a":1}""", context.ReadOnlySortedValueDictionaryStringInt32);

        static void Check<T>(string json, JsonTypeInfo<T> info)
        {
            var items = JsonSerializer.Deserialize(json, info);
            Assert.NotNull(items);
            Assert.Equal(json, JsonSerializer.Serialize(items, info));
        }
    }

    [Fact]
    public void JsonKeepsNestedItemsAndRespectsTheCallersOptions()
    {
        const string Json = """{"a":["1",null,"3"]}""";
        var options = new JsonSerializerOptions
        {
            NumberHandling = JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString
        };

        var items = JsonSerializer.Deserialize<ReadOnlyValueDictionary<string, ReadOnlyValueCollection<int?>>>(Json, options)!;

        Assert.Equal([1, null, 3], items["a"]);
        Assert.Equal(Json, JsonSerializer.Serialize(items, options));
        _ = Assert.Throws<NotSupportedException>(() => ((ICollection<int?>)items["a"]).Add(4));
    }

    [Fact]
    public void TryAddCannotChangeAPublishedDictionary()
    {
        var published = new ValueDictionary<string, int>().AsReadOnly();
        _ = Assert.Throws<NotSupportedException>(() => published.TryAdd("k", 1));
        Assert.Empty(published);
    }

    [Fact]
    public void ValueListsRejectWrites()
    {
        CheckList(ReadOnlyValueCollection<int>.Empty);
        CheckList(new());
        CheckList([1, 2]);
        CheckList(RoundTrip<ReadOnlyValueCollection<int>>("[1,2]"));

        static void CheckList(ReadOnlyValueCollection<int> items)
        {
            var equal = new ReadOnlyValueCollection<int>(items);
            CheckStable(items, equal, () =>
            {
                CheckCollection(items);
                IList list = items;
                Assert.True(list.IsReadOnly);
                _ = Assert.Throws<NotSupportedException>(() => list[0] = 3);
                _ = Assert.Throws<NotSupportedException>(() => list.Add(3));
                _ = Assert.Throws<NotSupportedException>(() => list.Insert(0, 3));
                _ = Assert.Throws<NotSupportedException>(() => list.Remove(1));
                _ = Assert.Throws<NotSupportedException>(() => list.RemoveAt(0));
                _ = Assert.Throws<NotSupportedException>(list.Clear);
            });
        }
    }

    [Fact]
    public void ValueSetsRejectWrites()
    {
        CheckSet(ReadOnlyValueSet<int>.Empty);
        CheckSet(new());
        CheckSet([1, 2]);
        CheckSet(RoundTrip<ReadOnlyValueSet<int>>("[1,2]"));

        static void CheckSet(ReadOnlyValueSet<int> items)
        {
            var equal = new ReadOnlyValueSet<int>(items);
            CheckStable(items, equal, () =>
            {
                CheckCollection(items);
                ISet<int> set = items;
                _ = Assert.Throws<NotSupportedException>(() => set.Add(3));
                _ = Assert.Throws<NotSupportedException>(() => set.UnionWith([3]));
                _ = Assert.Throws<NotSupportedException>(() => set.ExceptWith([1]));
                _ = Assert.Throws<NotSupportedException>(() => set.IntersectWith([2]));
                _ = Assert.Throws<NotSupportedException>(() => set.SymmetricExceptWith([1, 3]));
            });
        }
    }

    [Fact]
    public void KeyedCollectionsRejectWrites()
    {
        CheckKeyed(new());
        CheckKeyed(new(isReadOnly: false));
        CheckKeyed(new(isReadOnly: true));
        CheckKeyed(new([1, 2]));
        CheckKeyed(RoundTrip<TestReadOnlyKeyedValueCollection>("[1,2]"));

        static void CheckKeyed(TestReadOnlyKeyedValueCollection items)
        {
            var equal = new TestReadOnlyKeyedValueCollection(items);
            CheckStable(items, equal, () => CheckCollection(items));
            Assert.Equal(equal.Keys, items.Keys);
            foreach (var key in equal.Keys)
            {
                Assert.Equal(equal[key], items[key]);
            }
        }
    }

    private static void CheckCollection(ICollection<int> items)
    {
        _ = Assert.Throws<NotSupportedException>(() => items.Add(3));
        _ = Assert.Throws<NotSupportedException>(() => items.Remove(1));
        _ = Assert.Throws<NotSupportedException>(items.Clear);
        Assert.True(items.IsReadOnly);
    }

    [Fact]
    public void DictionariesRejectWrites()
    {
        var source = new ValueDictionary<string, int> { ["a"] = 1 };
        CheckDictionary(ReadOnlyValueDictionary<string, int>.Empty);
        CheckDictionary(new ReadOnlyValueDictionary<string, int>());
        CheckDictionary(source.AsReadOnly());
        CheckDictionary(source.CreateSnapshot());
        CheckDictionary(RoundTrip<ReadOnlyValueDictionary<string, int>>("""{"a":1}"""));
        CheckDictionary(ReadOnlySortedValueDictionary<string, int>.Empty);
        CheckDictionary(new ReadOnlySortedValueDictionary<string, int>());
        CheckDictionary(new ReadOnlySortedValueDictionary<string, int>(source));
        CheckDictionary(RoundTrip<ReadOnlySortedValueDictionary<string, int>>("""{"a":1}"""));

        static void CheckDictionary(IDictionary<string, int> items)
        {
            IDictionary<string, int> equal = items is ReadOnlySortedValueDictionary<string, int>
                ? new ReadOnlySortedValueDictionary<string, int>(items)
                : new ReadOnlyValueDictionary<string, int>(items);
            CheckStable(items, equal, () =>
            {
                _ = Assert.Throws<NotSupportedException>(() => items.TryAdd("b", 2));
                _ = Assert.Throws<NotSupportedException>(() => items["a"] = 3);
                _ = Assert.Throws<NotSupportedException>(() => items["b"] = 2);
                _ = Assert.Throws<NotSupportedException>(() => items.Add("b", 2));
                _ = Assert.Throws<NotSupportedException>(() => items.Add(new KeyValuePair<string, int>("b", 2)));
                _ = Assert.Throws<NotSupportedException>(() => items.Remove("a"));
                _ = Assert.Throws<NotSupportedException>(() => items.Remove(new KeyValuePair<string, int>("a", 1)));
                _ = Assert.Throws<NotSupportedException>(items.Clear);
                Assert.True(items.IsReadOnly);
                if (equal.ContainsKey("a"))
                {
                    Assert.False(items.TryAdd("a", 3));
                    _ = Assert.Throws<NotSupportedException>(() => items.Remove("a", out _));
                    Assert.Equal(1, items["a"]);
                }
            });
        }
    }

    private static void CheckStable<T>(T items, T equal, Action tryWrites) where T : IEnumerable
    {
        var contents = items.Cast<object>().ToArray();
        var hash = items.GetHashCode();
        var lookup = new Dictionary<T, int> { [items] = 42 };
        tryWrites();
        Assert.Equal(contents, items.Cast<object>());
        Assert.True(items.Equals(equal));
        Assert.True(equal.Equals(items));
        Assert.Equal(hash, items.GetHashCode());
        Assert.Equal(42, lookup[items]);
        Assert.Equal(42, lookup[equal]);
    }

    private static T RoundTrip<T>(string json) where T : class
    {
        var items = JsonSerializer.Deserialize<T>(json)!;
        var written = JsonSerializer.Serialize(items);
        Assert.Equal(json, written);
        Assert.Equal(items, JsonSerializer.Deserialize<T>(written));
        return items;
    }
}

[JsonSerializable(typeof(ReadOnlyValueCollection<int>))]
[JsonSerializable(typeof(TestReadOnlyKeyedValueCollection))]
[JsonSerializable(typeof(ReadOnlyValueDictionary<string, int>))]
[JsonSerializable(typeof(ReadOnlySortedValueDictionary<string, int>))]
internal sealed partial class ValueCollectionJsonContext : JsonSerializerContext;
