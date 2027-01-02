// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Text.Json;

namespace Axiotypic.Collections.Generic;

public class LookupComparerTests
{
    private static readonly IEqualityComparer<string> ByLength = new LengthComparer();

    public static TheoryData<IEqualityComparer<string>?, string, bool> Comparers => new()
    {
        // The comparer, another spelling of "id", and whether the comparer treats the two as equal.
        { null, "ID", false },
        { EqualityComparer<string>.Default, "ID", false },
        { StringComparer.Ordinal, "ID", false },
        { StringComparer.OrdinalIgnoreCase, "ID", true },
        { StringComparer.InvariantCultureIgnoreCase, "ID", true },
        { ByLength, "xy", true },
    };

    [Fact]
    public void AnEditedCopyOfADictionaryKeepsItsLookupRules()
    {
        var source = new ReadOnlyValueDictionary<string, int>(
            new Dictionary<string, int> { ["id"] = 1 }, StringComparer.OrdinalIgnoreCase);

        var edits = source.CreateMutableCopy();
        edits["ID"] = 2;
        var result = edits.CreateSnapshot();

        Assert.Equal([KeyValuePair.Create("id", 2)], result);
        Assert.Equal(2, result["ID"]);
        Assert.Equal(2, result["id"]);
        Assert.Equal([KeyValuePair.Create("id", 1)], source);
        Assert.Same(StringComparer.OrdinalIgnoreCase, result.Comparer);
    }

    [Fact]
    public void AnEditedCopyOfASetKeepsItsLookupRules()
    {
        var source = new ReadOnlyValueSet<string>(["id"], StringComparer.OrdinalIgnoreCase);

        var edits = source.CreateMutableCopy();
        Assert.False(edits.Add("ID"));
        Assert.True(edits.Add("other"));
        var result = edits.CreateSnapshot();
        edits.Clear();

        Assert.Equal(["id", "other"], result.Order(StringComparer.Ordinal));
        Assert.True(result.IsSupersetOf(["ID"]));
        Assert.Equal(["id"], source.ToArray());
        Assert.Same(StringComparer.OrdinalIgnoreCase, result.Comparer);
    }

    [Theory]
    [MemberData(nameof(Comparers))]
    public void ADictionaryUsesAndReportsItsComparer(IEqualityComparer<string>? comparer, string other, bool same)
    {
        KeyValuePair<string, int>[] entries = [new("id", 1)];
        var filled = new ValueDictionary<string, int>([], comparer) { ["id"] = 1 };
        var fromSequence = new ValueDictionary<string, int>(entries, comparer);
        var fromDictionary = new ValueDictionary<string, int>(new Dictionary<string, int>(entries), comparer);

        Assert.All([filled, fromSequence, fromDictionary], dictionary =>
        {
            var snapshot = dictionary.CreateSnapshot();
            var copy = snapshot.CreateMutableCopy();
            var expected = comparer ?? EqualityComparer<string>.Default;
            Assert.Same(expected, dictionary.Comparer);
            Assert.Same(expected, snapshot.Comparer);
            Assert.Same(expected, dictionary.AsReadOnly().Comparer);
            Assert.Same(expected, copy.Comparer);
            Assert.Equal(same, dictionary.ContainsKey(other));
            Assert.Equal(same, snapshot.ContainsKey(other));
            Assert.Equal(!same, copy.TryAdd(other, 2));
            _ = Assert.Single(dictionary);
            _ = Assert.Single(snapshot);
        });
    }

    [Theory]
    [MemberData(nameof(Comparers))]
    public void ASetUsesAndReportsItsComparer(IEqualityComparer<string>? comparer, string other, bool same)
    {
        var filled = new ValueSet<string>([], comparer) { "id" };
        var copied = new ValueSet<string>(["id"], comparer);

        Assert.All([filled, copied], set =>
        {
            var snapshot = set.CreateSnapshot();
            var copy = snapshot.CreateMutableCopy();
            var expected = comparer ?? EqualityComparer<string>.Default;
            Assert.Same(expected, set.Comparer);
            Assert.Same(expected, snapshot.Comparer);
            Assert.Same(expected, copy.Comparer);
            Assert.Same(expected, new ReadOnlyValueSet<string>(["id"], comparer).Comparer);
            Assert.Equal(same, set.Contains(other));
            Assert.Equal(same, snapshot.Contains(other));
            Assert.Equal(!same, copy.Add(other));
            _ = Assert.Single(set);
            _ = Assert.Single(snapshot);
        });
    }

    [Fact]
    public void EmptyCollectionsKeepTheirComparer()
    {
        var comparer = StringComparer.OrdinalIgnoreCase;
        var set = new ValueSet<string>([], comparer).CreateSnapshot().CreateMutableCopy();
        var dictionary = new ValueDictionary<string, int>([], comparer).CreateSnapshot().CreateMutableCopy();

        Assert.Empty(set);
        Assert.Empty(dictionary);
        Assert.Same(comparer, set.Comparer);
        Assert.Same(comparer, dictionary.Comparer);
        Assert.Same(comparer, new ReadOnlyValueSet<string>([], comparer).Comparer);
        Assert.Same(EqualityComparer<string>.Default, ReadOnlyValueSet<string>.Empty.Comparer);
        Assert.Same(EqualityComparer<string>.Default, ReadOnlyValueDictionary<string, int>.Empty.Comparer);
        Assert.Same(Comparer<string>.Default, ReadOnlySortedValueDictionary<string, int>.Empty.Comparer);
    }

    [Fact]
    public void AMutableCopyOfEmptyLeavesTheSharedInstanceEmpty()
    {
        ReadOnlyValueSet<int>.Empty.CreateMutableCopy().Add(1);
        ReadOnlyValueDictionary<int, int>.Empty.CreateMutableCopy().Add(1, 1);

        Assert.Empty(ReadOnlyValueSet<int>.Empty);
        Assert.Empty(ReadOnlyValueDictionary<int, int>.Empty);
    }

    [Fact]
    public void ACopyRejectsKeysThatItsComparerTreatsAsEqual()
    {
        var source = new Dictionary<string, int> { ["a"] = 1, ["A"] = 2 };

        Assert.Throws<ArgumentException>(() => new ValueDictionary<string, int>(source, StringComparer.OrdinalIgnoreCase));
        Assert.Throws<ArgumentException>(
            () => new ValueDictionary<string, int>(source.AsEnumerable(), StringComparer.OrdinalIgnoreCase));
        Assert.Throws<ArgumentException>(
            () => new ValueDictionary<string, int>([], StringComparer.OrdinalIgnoreCase) { { "a", 1 }, { "A", 2 } });
        Assert.Equal(2, new ValueDictionary<string, int>(source, StringComparer.Ordinal).Count);
    }

    [Fact]
    public void ASetKeepsTheFirstOfTheItemsThatItsComparerTreatsAsEqual()
    {
        string[] items = ["a", "A", "b"];

        Assert.Equal(["a", "b"], new ValueSet<string>(items, StringComparer.OrdinalIgnoreCase).ToArray());
        Assert.Equal(["a", "b"], new ReadOnlyValueSet<string>(items, StringComparer.OrdinalIgnoreCase).ToArray());
        Assert.Equal(["a"], new ValueSet<string>(items, ByLength).ToArray());
    }

    [Fact]
    public void SetsAreEqualOnlyWithEqualComparers()
    {
        var ignoreCase = new ValueSet<string>(["a", "b"], StringComparer.OrdinalIgnoreCase);
        var upper = new ValueSet<string>(["B", "A"], StringComparer.OrdinalIgnoreCase);
        var ordinal = new ValueSet<string>(["a", "b"], StringComparer.Ordinal);

        Assert.True(ignoreCase == upper);
        Assert.Equal(ignoreCase.GetHashCode(), upper.GetHashCode());
        Assert.False(ignoreCase == ordinal);
        Assert.True(ignoreCase.CreateSnapshot() == upper.CreateSnapshot());
        Assert.Equal(ignoreCase.CreateSnapshot().GetHashCode(), upper.CreateSnapshot().GetHashCode());
        Assert.False(ignoreCase.CreateSnapshot() == ordinal.CreateSnapshot());

        // Two instances of a comparer that defines its own equality are interchangeable.
        Assert.True(new ValueSet<string>(["aa"], new LengthComparer()) == new ValueSet<string>(["bb"], new LengthComparer()));
    }

    [Fact]
    public void DictionariesIgnoreTheLookupComparerWhenTheyCompare()
    {
        var ignoreCase = new ValueDictionary<string, int>([], StringComparer.OrdinalIgnoreCase) { ["a"] = 1, ["b"] = 2 };
        var byLength = new ValueDictionary<string, int>([], ByLength) { ["a"] = 1 };
        var ordinal = new ValueDictionary<string, int> { ["b"] = 2, ["a"] = 1 };
        var upper = new ValueDictionary<string, int>([], StringComparer.OrdinalIgnoreCase) { ["A"] = 1, ["B"] = 2 };

        Assert.True(ignoreCase == ordinal);
        Assert.True(ordinal == ignoreCase);
        Assert.Equal(ignoreCase.GetHashCode(), ordinal.GetHashCode());
        Assert.False(ignoreCase == upper);
        Assert.False(upper == ignoreCase);
        Assert.True(byLength == new ValueDictionary<string, int> { ["a"] = 1 });
        Assert.False(byLength == new ValueDictionary<string, int>([], ByLength) { ["b"] = 1 });
    }

    [Fact]
    public void KeysAndItemsWithEqualHashCodesStayApart()
    {
        var comparer = new CollidingComparer();
        string[] items = ["a", "b", "c"];
        var dictionary = new ValueDictionary<string, int>(items.Select((item, i) => KeyValuePair.Create(item, i)), comparer);
        var set = new ValueSet<string>(items, comparer);
        var edits = dictionary.CreateSnapshot().CreateMutableCopy();
        edits["B"] = 5;

        Assert.Equal([new("a", 0), new("b", 5), new("c", 2)], edits.CreateSnapshot());
        Assert.Equal(1, dictionary["b"]);
        Assert.True(set.CreateSnapshot().IsSupersetOf(["C"]));
        Assert.False(set.IsSupersetOf(["d"]));
        Assert.True(set == new ValueSet<string>(["C", "B", "A"], comparer));
        Assert.False(set == new ValueSet<string>(["a", "b", "d"], comparer));
    }

    [Fact]
    public void NamedArgumentsSelectEachConstructor()
    {
        var comparer = StringComparer.OrdinalIgnoreCase;
        var first = new ReadOnlyValueDictionary<string, int>([new("a", 1)], comparer);
        IReadOnlyDictionary<string, int> readOnly = first;
        IDictionary<string, int> dictionary = first;
        IReadOnlySet<string> items = new ReadOnlyValueSet<string>(["a"], comparer);

        Assert.True(new ValueDictionary<string, int>(collection: readOnly, comparer: first.Comparer).ContainsKey("A"));
        Assert.True(new ValueDictionary<string, int>(source: dictionary, comparer: first.Comparer).ContainsKey("A"));
        Assert.True(new ValueDictionary<string, int>(collection: [], comparer: comparer) { ["a"] = 1 }.ContainsKey("A"));
        Assert.True(new ValueSet<string>(set: items, comparer: comparer).IsSupersetOf(["A"]));
        Assert.True(new ValueSet<string>(set: [], comparer: comparer) { "a" }.IsSupersetOf(["A"]));
        Assert.True(new ReadOnlyValueSet<string>(set: items, comparer: comparer).IsSupersetOf(["A"]));
    }

    [Fact]
    public void ANullComparerSelectsTheDefaultExceptWhenAReadOnlyDictionaryIsCopied()
    {
        var comparer = StringComparer.OrdinalIgnoreCase;
        var dictionary = new ReadOnlyValueDictionary<string, int>([new("a", 1)], comparer);
        var set = new ValueSet<string>(["a"], comparer);
        var readOnlySet = set.CreateSnapshot();

        Assert.False(new ValueDictionary<string, int>(dictionary, null).ContainsKey("A"));
        Assert.False(new ValueSet<string>(set, null).IsSupersetOf(["A"]));
        Assert.False(new ReadOnlyValueSet<string>(readOnlySet, null).IsSupersetOf(["A"]));
        Assert.True(new ReadOnlyValueDictionary<string, int>(dictionary, null).ContainsKey("A"));

        // Without a comparer, a set keeps the one of a source of its own type.
        Assert.True(new ValueSet<string>(set).IsSupersetOf(["A"]));
        Assert.True(new ReadOnlyValueSet<string>(readOnlySet).IsSupersetOf(["A"]));
        Assert.False(new ReadOnlyValueSet<string>(set).IsSupersetOf(["A"]));
        Assert.False(new ReadOnlyValueDictionary<string, int>(new ValueDictionary<string, int>(dictionary, comparer)).ContainsKey("A"));
    }

    [Fact]
    public void NullSourcesNameTheirParameter()
    {
        var comparer = StringComparer.Ordinal;

        Assert.Throws<ArgumentNullException>("source", () => new ValueDictionary<string, int>((IDictionary<string, int>)null!));
        Assert.Throws<ArgumentNullException>(
            "collection", () => new ValueDictionary<string, int>((IEnumerable<KeyValuePair<string, int>>)null!));
        Assert.Throws<ArgumentNullException>(
            "source", () => new ValueDictionary<string, int>((IDictionary<string, int>)null!, comparer));
        Assert.Throws<ArgumentNullException>(
            "collection", () => new ValueDictionary<string, int>((IEnumerable<KeyValuePair<string, int>>)null!, comparer));
        Assert.Throws<ArgumentNullException>("set", () => new ValueSet<string>(null!, comparer));
        Assert.Throws<ArgumentNullException>("set", () => new ReadOnlyValueSet<string>(null!, comparer));
    }

    [Fact]
    public void ASortedDictionaryKeepsItsOrderThroughAnExplicitEdit()
    {
        var descending = Comparer<string>.Create((x, y) => StringComparer.OrdinalIgnoreCase.Compare(y, x));
        var source = new ReadOnlySortedValueDictionary<string, int>([new("a", 1), new("b", 2)], descending);

        var edits = new SortedDictionary<string, int>(source, source.Comparer) { ["A"] = 3, ["c"] = 4 };
        var result = new ReadOnlySortedValueDictionary<string, int>(edits, edits.Comparer);

        Assert.Same(descending, source.Comparer);
        Assert.Same(descending, result.Comparer);
        Assert.Equal([new("c", 4), new("b", 2), new("a", 3)], result);
        Assert.Equal([new("b", 2), new("a", 1)], source);
        Assert.Same(Comparer<string>.Default, new ReadOnlySortedValueDictionary<string, int>(edits).Comparer);
    }

    [Fact]
    public void ACopyOfASubclassHoldsTheItemsThatItEnumerates()
    {
        var set = new ShoutingSet();
        var readOnlySet = new ReadOnlyShoutingSet();

        Assert.Equal(["HIDDEN"], set.CreateSnapshot().ToArray());
        Assert.Equal(["HIDDEN"], readOnlySet.CreateMutableCopy().ToArray());
        Assert.Same(StringComparer.OrdinalIgnoreCase, set.CreateSnapshot().Comparer);
        Assert.Same(StringComparer.OrdinalIgnoreCase, readOnlySet.CreateMutableCopy().Comparer);
    }

    [Fact]
    public void ASourceThatIsAlsoAComparerIsCopied()
    {
        // A constructor that took only a comparer would make these calls ambiguous.
        Assert.Equal([KeyValuePair.Create("id", 1)], new ValueDictionary<string, int>(new ComparingEntries { ["id"] = 1 }));
        Assert.Equal(["id"], new ValueSet<string>(new ComparingItems { "id" }).ToArray());
        Assert.Throws<ArgumentNullException>("source", () => new ValueDictionary<string, int>(null!));
        Assert.Throws<ArgumentNullException>("set", () => new ValueSet<string>(null!));
    }

    [Fact]
    public void JsonKeepsTheContentsButNotTheComparer()
    {
        var comparer = StringComparer.OrdinalIgnoreCase;
        var set = new ReadOnlyValueSet<string>(["id"], comparer);
        var dictionary = new ReadOnlyValueDictionary<string, int>([new("id", 1)], comparer);

        var readSet = JsonSerializer.Deserialize<ReadOnlyValueSet<string>>(JsonSerializer.Serialize(set))!;
        var readDictionary = JsonSerializer.Deserialize<ReadOnlyValueDictionary<string, int>>(JsonSerializer.Serialize(dictionary))!;

        Assert.Same(EqualityComparer<string>.Default, readSet.Comparer);
        Assert.Same(EqualityComparer<string>.Default, readDictionary.Comparer);
        Assert.False(readSet == set);
        Assert.True(readDictionary == dictionary);
        Assert.False(readDictionary.ContainsKey("ID"));
        Assert.True(new ReadOnlyValueSet<string>(readSet, comparer) == set);
        Assert.True(new ReadOnlyValueDictionary<string, int>(readDictionary, comparer).ContainsKey("ID"));
    }

    [Fact]
    public void JsonCanMergeKeysThatTheComparerKeptApart()
    {
        var byReference = new ReadOnlyValueDictionary<string, int>(
            [new(new string('a', 1), 1), new(new string('a', 1), 2)], ReferenceEqualityComparer.Instance);
        var read = JsonSerializer.Deserialize<ReadOnlyValueDictionary<string, int>>(JsonSerializer.Serialize(byReference))!;
        Assert.Equal(2, byReference.Count);
        _ = Assert.Single(read);

        // Ordinal keys survive if they are read into a dictionary that compares them exactly.
        var ordinal = new ReadOnlySortedValueDictionary<string, int>([new("\u00e9", 1), new("e\u0301", 2)], StringComparer.Ordinal);
        var entries = JsonSerializer.Deserialize<Dictionary<string, int>>(JsonSerializer.Serialize(ordinal))!;
        var restored = new ReadOnlySortedValueDictionary<string, int>(entries, ordinal.Comparer);
        Assert.Equal(2, restored.Count);
        Assert.True(restored == ordinal);
    }

    private sealed class ComparingEntries : Dictionary<string, int>, IEqualityComparer<string>
    {
        public bool Equals(string? x, string? y)
        {
            return string.Equals(x, y, StringComparison.Ordinal);
        }

        public int GetHashCode(string obj)
        {
            return 0;
        }
    }

    private sealed class ComparingItems : List<string>, IEqualityComparer<string>
    {
        public bool Equals(string? x, string? y)
        {
            return string.Equals(x, y, StringComparison.Ordinal);
        }

        public int GetHashCode(string obj)
        {
            return 0;
        }
    }

    private sealed class ShoutingSet()
        : ValueSet<string>(new HashSet<string>(["hidden"], StringComparer.OrdinalIgnoreCase), CollectionOwnership.Transfer),
          IEnumerable<string>
    {
        IEnumerator<string> IEnumerable<string>.GetEnumerator()
        {
            yield return "HIDDEN";
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return ((IEnumerable<string>)this).GetEnumerator();
        }
    }

    private sealed class ReadOnlyShoutingSet()
        : ReadOnlyValueSet<string>(["hidden"], StringComparer.OrdinalIgnoreCase), IEnumerable<string>
    {
        IEnumerator<string> IEnumerable<string>.GetEnumerator()
        {
            yield return "HIDDEN";
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return ((IEnumerable<string>)this).GetEnumerator();
        }
    }

    private sealed class LengthComparer : IEqualityComparer<string>
    {
        public bool Equals(string? x, string? y)
        {
            return x?.Length == y?.Length;
        }

        public int GetHashCode(string obj)
        {
            return obj.Length;
        }

        public override bool Equals(object? obj)
        {
            return obj is LengthComparer;
        }

        public override int GetHashCode()
        {
            return 1;
        }
    }

    private sealed class CollidingComparer : IEqualityComparer<string>
    {
        public bool Equals(string? x, string? y)
        {
            return StringComparer.OrdinalIgnoreCase.Equals(x, y);
        }

        public int GetHashCode(string obj)
        {
            return 0;
        }
    }
}
