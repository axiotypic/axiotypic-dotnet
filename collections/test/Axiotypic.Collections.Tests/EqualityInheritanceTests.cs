// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;

namespace Axiotypic.Collections.Generic;

public class EqualityInheritanceTests
{
    [Fact]
    public void NoDerivedClassCanOverrideTheEqualityOfAValueCollection()
    {
        Type[] valueCollections =
        [
            .. typeof(ReadOnlyValueCollection<>).Assembly.GetExportedTypes().Where(type => type.IsClass
                && type.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEquatable<>)
                    && i.GenericTypeArguments[0].Name == type.Name))
        ];

        // Without this the test could pass because it found no types.
        Assert.Equal(
            [
                typeof(ReadOnlyKeyedValueCollection<,>), typeof(ReadOnlySortedValueDictionary<,>), typeof(ReadOnlyValueCollection<>),
                typeof(ReadOnlyValueDictionary<,>), typeof(ReadOnlyValueSet<>), typeof(ValueCollection<>), typeof(ValueDictionary<,>),
                typeof(ValueSet<>)
            ],
            valueCollections.OrderBy(type => type.Name, StringComparer.Ordinal));

        foreach (var type in valueCollections)
        {
            MethodInfo[] members =
            [
                .. type.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                    .Where(method => method.Name is nameof(Equals) or nameof(GetHashCode))
            ];
            Assert.Equal(3, members.Length);
            Assert.All(members, member => Assert.True(type.IsSealed || member.IsFinal, $"{type.Name}.{member}"));
        }
    }

    [Fact]
    public void ListsCompareTheirItemsAcrossDerivedClasses()
    {
        AssertEqualOnlyWithinGroups<ReadOnlyValueCollection<string>>(
            [
                [new(["a", "b"]), new FirstList(["a", "b"]), new SecondList(["a", "b"])],
                [new(["b", "a"]), new FirstList(["b", "a"]), new SecondList(["b", "a"])],
                [new(["A", "b"]), new FirstList(["A", "b"])],
                [new(), new FirstList([])],
            ],
            (x, y) => x == y, (x, y) => x != y);
    }

    [Fact]
    public void ReadOnlySetsCompareTheirItemsAndComparersAcrossDerivedClasses()
    {
        AssertEqualOnlyWithinGroups<ReadOnlyValueSet<string>>(
            [
                [new(["a", "b"]), new FirstReadOnlySet(["b", "a"], null), new SecondReadOnlySet(["a", "b"], null)],
                [new FirstReadOnlySet(["a", "b"], StringComparer.OrdinalIgnoreCase), new SecondReadOnlySet(["B", "A"], StringComparer.OrdinalIgnoreCase)],
                [new(["A", "B"]), new FirstReadOnlySet(["A", "B"], null)],
                [new(), new FirstReadOnlySet([], null)],
            ],
            (x, y) => x == y, (x, y) => x != y);
    }

    [Fact]
    public void MutableSetsCompareTheirItemsAndComparersAcrossDerivedClasses()
    {
        AssertEqualOnlyWithinGroups<ValueSet<string>>(
            [
                [["a", "b"], new FirstSet(["b", "a"], null), new SecondSet(["a", "b"], null)],
                [new FirstSet(["a", "b"], StringComparer.OrdinalIgnoreCase), new SecondSet(["B", "A"], StringComparer.OrdinalIgnoreCase)],
                [["A", "B"], new FirstSet(["A", "B"], null)],
                [[], new FirstSet([], null)],
            ],
            (x, y) => x == y, (x, y) => x != y);
    }

    [Fact]
    public void DictionariesCompareTheirEntriesAcrossDerivedClasses()
    {
        AssertEqualOnlyWithinGroups<ReadOnlyValueDictionary<string, int>>(
            [
                [new([new("a", 1)]), new IgnoreCaseDictionary([new("a", 1)]), new SecondDictionary([new("a", 1)])],
                [new([new("A", 1)]), new IgnoreCaseDictionary([new("A", 1)]), new SecondDictionary([new("A", 1)])],
                [new([new("a", 2)]), new IgnoreCaseDictionary([new("a", 2)])],
                [new(), new IgnoreCaseDictionary([])],
            ],
            (x, y) => x == y, (x, y) => x != y);
    }

    [Fact]
    public void SortedDictionariesCompareTheirEntriesAcrossDerivedClasses()
    {
        AssertEqualOnlyWithinGroups<ReadOnlySortedValueDictionary<string, int>>(
            [
                [new([new("a", 1)]), new IgnoreCaseSortedDictionary([new("a", 1)]), new SecondSortedDictionary([new("a", 1)])],
                [new([new("A", 1)]), new IgnoreCaseSortedDictionary([new("A", 1)]), new SecondSortedDictionary([new("A", 1)])],
                [new([new("a", 2)]), new IgnoreCaseSortedDictionary([new("a", 2)])],
                [new(), new IgnoreCaseSortedDictionary([])],
            ],
            (x, y) => x == y, (x, y) => x != y);
    }

    [Fact]
    public void KeyedCollectionsCompareTheirValuesInOrderEvenIfTheirKeysDiffer()
    {
        var byNumber = new TestReadOnlyKeyedValueCollection([12, 15]);
        var byNegative = new KeyedByNegative([12, 15]);

        // Without this the test could pass because both have the same keys.
        Assert.Equal(["12", "15"], byNumber.Keys);
        Assert.Equal(["-12", "-15"], byNegative.Keys);

        AssertEqualOnlyWithinGroups<ReadOnlyKeyedValueCollection<string, int>>(
            [
                [byNumber, byNegative, new TestReadOnlyKeyedValueCollection(byNegative)],
                [new TestReadOnlyKeyedValueCollection([15, 12]), new KeyedByNegative([15, 12])],
                [new TestReadOnlyKeyedValueCollection([12]), new KeyedByNegative([12])],
                [new TestReadOnlyKeyedValueCollection(), new KeyedByNegative([])],
            ],
            (x, y) => x == y, (x, y) => x != y);
    }

    [Fact]
    public void SetEqualsUsesTheComparerOfTheSetThatItIsCalledOn()
    {
        ReadOnlyValueSet<string> ordinal = new(["a"]);
        ReadOnlyValueSet<string> ignoreCase = new FirstReadOnlySet(["A"], StringComparer.OrdinalIgnoreCase);

        Assert.True(ignoreCase.SetEquals(ordinal));
        Assert.False(ordinal.SetEquals(ignoreCase));
        Assert.False(ignoreCase.Equals(ordinal));
        Assert.False(ordinal.Equals(ignoreCase));
    }

    // The package README shows this comparer.
    [Fact]
    public void AnExternalComparerCanIgnoreTheCaseOfKeys()
    {
        var comparer = new IgnoreKeyCase();
        ReadOnlyValueDictionary<string, int>[][] groups =
        [
            [new([new("a", 1), new("b", 2)]), new([new("B", 2), new("A", 1)]), new IgnoreCaseDictionary([new("A", 1), new("b", 2)])],
            [new([new("a", 2), new("b", 1)]), new IgnoreCaseDictionary([new("A", 2), new("B", 1)])],
            [new([new("a", 1), new("A", 2)]), new([new("A", 1), new("a", 2)])],
            [new([new("a", 1)]), new IgnoreCaseDictionary([new("A", 1)])],
            [new()],
        ];

        AssertEqualOnlyWithinGroups(groups, comparer);
        Assert.NotEqual(groups[0][0], groups[0][1]);
    }

    /// <summary>
    /// Checks every ordered pair, so equality is reflexive, symmetric and transitive over these instances.
    /// </summary>
    private static void AssertEqualOnlyWithinGroups<T>(T[][] groups, Func<T?, T?, bool> equal, Func<T?, T?, bool> notEqual)
        where T : class, IEquatable<T>
    {
        AssertEqualOnlyWithinGroups(groups, EqualityComparer<T>.Default);

        foreach (var (left, leftGroup) in Flatten(groups))
        {
            foreach (var (right, rightGroup) in Flatten(groups))
            {
                var expected = leftGroup == rightGroup;
                Assert.Equal(expected, left.Equals(right));
                Assert.Equal(expected, left.Equals((object)right));
                Assert.Equal(expected, equal(left, right));
                Assert.Equal(!expected, notEqual(left, right));
            }

            Assert.False(left.Equals((T?)null));
            Assert.False(left.Equals((object?)null));
            Assert.False(equal(left, null));
            Assert.False(equal(null, left));
            Assert.True(notEqual(left, null));
            Assert.True(notEqual(null, left));
        }

        Assert.True(equal(null, null));
        Assert.False(notEqual(null, null));
    }

    private static void AssertEqualOnlyWithinGroups<T>(T[][] groups, IEqualityComparer<T> comparer) where T : class
    {
        foreach (var (left, leftGroup) in Flatten(groups))
        {
            var keyed = new Dictionary<T, int>(comparer) { [left] = leftGroup };
            foreach (var (right, rightGroup) in Flatten(groups))
            {
                var expected = leftGroup == rightGroup;
                Assert.Equal(expected, comparer.Equals(left, right));
                Assert.Equal(expected, keyed.ContainsKey(right));
                if (expected)
                {
                    Assert.Equal(comparer.GetHashCode(left), comparer.GetHashCode(right));
                }
            }

            Assert.False(comparer.Equals(left, null));
            Assert.False(comparer.Equals(null, left));
        }

        Assert.True(comparer.Equals(null, null));
    }

    private static IEnumerable<(T Item, int Group)> Flatten<T>(T[][] groups)
        => groups.SelectMany((items, group) => items.Select(item => (item, group)));

    private sealed class IgnoreKeyCase : IEqualityComparer<ReadOnlyValueDictionary<string, int>>
    {
        public bool Equals(ReadOnlyValueDictionary<string, int>? x, ReadOnlyValueDictionary<string, int>? y)
            => ReferenceEquals(x, y) || (x is not null && y is not null && Entries(x).SequenceEqual(Entries(y)));

        public int GetHashCode(ReadOnlyValueDictionary<string, int> obj)
        {
            var hash = new HashCode();
            foreach (var entry in Entries(obj))
            {
                hash.Add(entry);
            }

            return hash.ToHashCode();
        }

        private static IEnumerable<(string Key, int Value)> Entries(ReadOnlyValueDictionary<string, int> source)
            => source.Select(entry => (Key: entry.Key.ToUpperInvariant(), entry.Value))
                .OrderBy(entry => entry.Key, StringComparer.Ordinal)
                .ThenBy(entry => entry.Value);
    }

    private sealed class FirstList(IEnumerable<string> items) : ReadOnlyValueCollection<string>(items);

    private sealed class SecondList(List<string> items) : ReadOnlyValueCollection<string>(items, CollectionOwnership.Transfer);

    private sealed class FirstReadOnlySet(string[] items, IEqualityComparer<string>? comparer)
        : ReadOnlyValueSet<string>(new HashSet<string>(items, comparer), CollectionOwnership.Transfer);

    private sealed class SecondReadOnlySet(string[] items, IEqualityComparer<string>? comparer)
        : ReadOnlyValueSet<string>(new HashSet<string>(items, comparer), CollectionOwnership.Transfer);

    private sealed class FirstSet(string[] items, IEqualityComparer<string>? comparer)
        : ValueSet<string>(new HashSet<string>(items, comparer), CollectionOwnership.Transfer);

    private sealed class SecondSet(string[] items, IEqualityComparer<string>? comparer)
        : ValueSet<string>(new HashSet<string>(items, comparer), CollectionOwnership.Transfer);

    private sealed class IgnoreCaseDictionary(IEnumerable<KeyValuePair<string, int>> entries)
        : ReadOnlyValueDictionary<string, int>(entries, StringComparer.OrdinalIgnoreCase);

    private sealed class SecondDictionary(IEnumerable<KeyValuePair<string, int>> entries)
        : ReadOnlyValueDictionary<string, int>(entries);

    private sealed class IgnoreCaseSortedDictionary(IEnumerable<KeyValuePair<string, int>> entries)
        : ReadOnlySortedValueDictionary<string, int>(entries, StringComparer.OrdinalIgnoreCase);

    private sealed class SecondSortedDictionary(IEnumerable<KeyValuePair<string, int>> entries)
        : ReadOnlySortedValueDictionary<string, int>(entries, StringComparer.Ordinal);

    private sealed class KeyedByNegative(IEnumerable<int> items) : ReadOnlyKeyedValueCollection<string, int>(items)
    {
        protected override string GetKeyForItem(int item) => (-item).ToString(CultureInfo.InvariantCulture);
    }
}
