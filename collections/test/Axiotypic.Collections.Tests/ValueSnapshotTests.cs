// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Copies, slices and filters that still compare their contents.
/// </summary>
public sealed class ValueSnapshotTests
{
    public static TheoryData<int?[]> Items => new(
        [],
        [1, 2, 3],
        [2, 1, 2],
        [null, 1, null]);

    [Theory]
    [MemberData(nameof(Items))]
    public void EqualListsGiveEqualSnapshots(int?[] items)
    {
        var first = new ValueList<int?>(items).ToReadOnlyValueList();
        var second = new ValueList<int?>(items).ToReadOnlyValueList();

        AssertEqual(first, second);
        Assert.Equal(items, first);
    }

    [Theory]
    [MemberData(nameof(Items))]
    public void EqualSetsGiveEqualSnapshots(int?[] items)
    {
        var first = new ValueSet<int?>(items).ToReadOnlyValueSet();
        var second = new ValueSet<int?>(items.Reverse()).ToReadOnlyValueSet();

        AssertEqual(first, second);
        Assert.Equal(items.Distinct().Order(), first.Order());
    }

    [Fact]
    public void ListsThatDifferInOrderOrRepeatsGiveDifferentSnapshots()
    {
        ValueList<int> list = [1, 2];
        ValueList<int> reversed = [2, 1];
        ValueList<int> repeated = [1, 2, 2];

        Assert.True(list.ToReadOnlyValueList() != reversed.ToReadOnlyValueList());
        Assert.True(list.ToReadOnlyValueList() != repeated.ToReadOnlyValueList());
    }

    [Fact]
    public void EditsToTheSourceLeaveTheCopiesIntact()
    {
        ValueList<int> list = [1, 2, 3, 4];
        var snapshot = list.ToReadOnlyValueList();
        var slice = list[1..3].ToReadOnlyValueList();
        var even = list.FindAll(item => item % 2 == 0).ToReadOnlyValueList();
        ValueSet<int> set = [1, 2];
        var items = set.ToReadOnlyValueSet();

        list[1] = 20;
        list.Add(5);
        _ = set.Remove(1);
        _ = set.Add(3);

        Assert.Equal([1, 2, 3, 4], snapshot);
        Assert.Equal([2, 3], slice);
        Assert.Equal([2, 4], even);
        Assert.Equal([1, 2], items.Order());
    }

    [Fact]
    public void EqualListsGiveEqualSlices()
    {
        ValueList<int> first = [1, 2, 2, 3];
        ValueList<int> second = [1, 2, 2, 3];

        Check([2, 2], list => list.Slice(1, 2));
        Check([2, 2], list => list[1..3]);
        Check([2, 3], list => list[^2..]);
        Check([1, 2, 2, 3], list => list[..]);
        Check([], list => list[4..]);
        Check([2, 2], list => list.Skip(1).Take(2));

        void Check(int[] expected, Func<ValueList<int>, IEnumerable<int>> slice)
        {
            AssertEqual(slice(first).ToReadOnlyValueList(), slice(second).ToReadOnlyValueList());
            Assert.Equal(expected, slice(first).ToReadOnlyValueList());
        }
    }

    [Fact]
    public void EqualListsGiveEqualFilteredLists()
    {
        ValueList<string?> first = ["b", null, "a", "b"];
        ValueList<string?> second = ["b", null, "a", "b"];

        Check(["b", "b"], list => list.FindAll(item => item == "b"));
        Check(["b", null, "b"], list => list.Where(item => item != "a"));
        Check([], list => list.FindAll(item => item == "c"));

        void Check(string?[] expected, Func<ValueList<string?>, IEnumerable<string?>> filter)
        {
            AssertEqual(filter(first).ToReadOnlyValueList(), filter(second).ToReadOnlyValueList());
            Assert.Equal(expected, filter(first).ToReadOnlyValueList());
        }
    }

    [Fact]
    public void TheInheritedCopiesStillCompareByReference()
    {
        ValueList<int> first = [1, 2];
        ValueList<int> second = [1, 2];

        // The declared types also check that the return types have not changed.
        ReadOnlyListCollection<int> snapshot = first.CreateSnapshot();
        ReadOnlyListCollection<int> readOnly = first.AsReadOnly();
        ListCollection<int> range = first[..];
        ListCollection<int> filtered = first.FindAll(_ => true);

        Assert.False(snapshot.Equals(second.CreateSnapshot()));
        Assert.False(readOnly.Equals(second.AsReadOnly()));
        Assert.False(range.Equals(second[..]));
        Assert.False(filtered.Equals(second.FindAll(_ => true)));
    }

    [Fact]
    public void EmptyListsShareOneSnapshotButNotSlicesOrFilteredLists()
    {
        ValueList<int> first = [];
        ValueList<int> second = [];

        Assert.Same(ReadOnlyListCollection<int>.Empty, first.CreateSnapshot());
        Assert.Same(first.AsReadOnly(), second.CreateSnapshot());
        Assert.False(first[..].Equals(second[..]));
        Assert.False(first.FindAll(_ => true).Equals(second.FindAll(_ => true)));
    }

    [Fact]
    public void ACopyOfAValueSetKeepsItsComparer()
    {
        var mutable = new Names(["a", "b"], StringComparer.OrdinalIgnoreCase);
        var readOnly = new ReadOnlyNames(["B", "A"], StringComparer.OrdinalIgnoreCase);
        IEnumerable<string> sequence = mutable;

        AssertEqual(mutable.ToReadOnlyValueSet(), readOnly.ToReadOnlyValueSet());
        AssertEqual(mutable.ToReadOnlyValueSet(), sequence.ToReadOnlyValueSet());
        Assert.True(mutable.ToReadOnlyValueSet().SetEquals(["A", "B"]));
    }

    [Fact]
    public void ACopyOfAnEmptyValueSetKeepsItsComparer()
    {
        var ignoresCase = new Names([], StringComparer.OrdinalIgnoreCase).ToReadOnlyValueSet();

        AssertEqual(ignoresCase, new Names([], StringComparer.OrdinalIgnoreCase).ToReadOnlyValueSet());
        Assert.False(ignoresCase == new ValueSet<string>().ToReadOnlyValueSet());
    }

    [Fact]
    public void ACopyOfAHashSetKeepsItsComparerAndItems()
    {
        var ignoresCase = new HashSet<string>(["a"], StringComparer.OrdinalIgnoreCase);
        var references = new HashSet<string>(ReferenceEqualityComparer.Instance) { new('a', 1), new('a', 1) };

        Assert.True(ignoresCase.ToReadOnlyValueSet().SetEquals(["A"]));
        Assert.Equal(2, references.ToReadOnlyValueSet().Count);
        _ = Assert.Single(references.ToReadOnlyValueSet(comparer: null));
    }

    [Fact]
    public void ACopyOfAnotherSourceUsesTheDefaultComparer()
    {
        var names = new Names(["a"], StringComparer.OrdinalIgnoreCase);

        Assert.False(names.Where(_ => true).ToReadOnlyValueSet().SetEquals(["A"]));
    }

    [Fact]
    public void AFilteredSetCanKeepTheComparer()
    {
        var first = new Names(["a", "bb", "cc"], StringComparer.OrdinalIgnoreCase);
        var second = new Names(["CC", "BB", "A"], StringComparer.OrdinalIgnoreCase);

        var left = first.Where(name => name.Length == 2).ToReadOnlyValueSet(StringComparer.OrdinalIgnoreCase);
        var right = second.Where(name => name.Length == 2).ToReadOnlyValueSet(StringComparer.OrdinalIgnoreCase);

        AssertEqual(left, right);
        Assert.Equal(["bb", "cc"], left.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void AnExplicitComparerReplacesThatOfTheSource()
    {
        var byLength = new LengthComparer();
        ValueSet<string> ordinal = ["a", "b", "cc"];
        var ignoresCase = new Names(["a"], StringComparer.OrdinalIgnoreCase);

        var lengths = ordinal.ToReadOnlyValueSet(byLength);

        Assert.Equal(2, lengths.Count);
        Assert.True(lengths.SetEquals(["z", "yy"]));
        Assert.False(ignoresCase.ToReadOnlyValueSet(comparer: null).SetEquals(["A"]));
    }

    [Fact]
    public void ANullSourceNamesTheArgument()
    {
        IEnumerable<int> items = null!;

        _ = Assert.Throws<ArgumentNullException>("items", () => items.ToReadOnlyValueList());
        _ = Assert.Throws<ArgumentNullException>("items", () => items.ToReadOnlyValueSet());
        _ = Assert.Throws<ArgumentNullException>("items", () => items.ToReadOnlyValueSet(comparer: null));
    }

    private static void AssertEqual<T>(ReadOnlyValueList<T> left, ReadOnlyValueList<T> right)
    {
        Assert.NotSame(left, right);
        Assert.True(left == right);
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
    }

    private static void AssertEqual<T>(ReadOnlyValueSet<T> left, ReadOnlyValueSet<T> right)
    {
        Assert.NotSame(left, right);
        Assert.True(left == right);
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
    }

    private sealed class Names(IEnumerable<string> names, IEqualityComparer<string> comparer)
        : ValueSet<string>(new HashSet<string>(names, comparer), CollectionOwnership.Transfer);

    private sealed class ReadOnlyNames(IEnumerable<string> names, IEqualityComparer<string> comparer)
        : ReadOnlyValueSet<string>(new HashSet<string>(names, comparer), CollectionOwnership.Transfer);

    private sealed class LengthComparer : IEqualityComparer<string>
    {
        public bool Equals(string? x, string? y) => x?.Length == y?.Length;

        public int GetHashCode(string obj) => obj.Length;
    }
}
