// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

/// <summary>
/// The wrappers pass the set behind another wrapper to <see cref="HashSet{T}"/>. These tests check that each operation
/// still gives the result that <see cref="HashSet{T}"/> gives for the plain items.
/// </summary>
public sealed class SetArgumentTests
{
    private static readonly string[][] s_contents = [[], ["a"], ["A"], ["b"], ["a", "A"], ["a", "b"], ["A", "b"], ["a", "A", "b"]];

    private static readonly StringComparer[] s_comparers = [StringComparer.Ordinal, StringComparer.OrdinalIgnoreCase];

    // Without a cast, the constructors would choose the overload that copies.
    private static readonly Func<HashSet<string>, IEnumerable<string>>[] s_wrappers =
    [
        set => new ValueSet<string>(new CustomValueSet(set)),
        set => new ReadOnlyValueSet<string>(new CustomReadOnlyValueSet(set)),
        set => new Set<string>(set),
        set => new Set<string>((ISet<string>)new Set<string>(set)),
        set => new Set<string>((ISet<string>)new SortedSet<string>(set, StringComparer.Ordinal)),
        set => new ReadOnlyWrappedSet<string>(set),
        set => new Set<string>(set).AsReadOnly(),
        set => new CustomValueSet(set),
        set => new CustomReadOnlyValueSet(set),
    ];

    [Fact]
    public void Queries_GiveTheResultForThePlainItems()
    {
        ForEachPair((left, right) =>
        {
            foreach (var wrapLeft in s_wrappers)
            {
                foreach (var wrapRight in s_wrappers)
                {
                    var set = wrapLeft(left);
                    var other = wrapRight(right);
                    var items = other.ToArray();
                    if (set is IReadOnlySet<string> readOnlySet)
                    {
                        Assert.Equal(Answers(readOnlySet, items), Answers(readOnlySet, other));
                    }

                    if (set is ISet<string> mutableSet)
                    {
                        Assert.Equal(Answers(mutableSet, items), Answers(mutableSet, other));
                    }
                }
            }
        });
    }

    [Fact]
    public void Changes_GiveTheResultForThePlainItems()
    {
        Action<ISet<string>, IEnumerable<string>>[] changes =
        [
            (set, other) => set.ExceptWith(other),
            (set, other) => set.IntersectWith(other),
            (set, other) => set.SymmetricExceptWith(other),
            (set, other) => set.UnionWith(other),
        ];

        ForEachPair((left, right) =>
        {
            foreach (var wrapRight in s_wrappers)
            {
                foreach (var change in changes)
                {
                    // Where the comparer treats two items as equal, the first one that the wrapper enumerates counts.
                    var expected = new HashSet<string>(left, left.Comparer);
                    change(expected, wrapRight(right).ToArray());

                    var set = new Set<string>((ISet<string>)new HashSet<string>(left, left.Comparer));
                    change(set, wrapRight(right));
                    Assert.Equal(expected.Order(StringComparer.Ordinal), set.Order(StringComparer.Ordinal));

                    var valueSet = new CustomValueSet(new(left, left.Comparer));
                    change(valueSet, wrapRight(right));
                    Assert.Equal(expected.Order(StringComparer.Ordinal), valueSet.Order(StringComparer.Ordinal));
                }
            }
        });
    }

    [Fact]
    public void Copies_AreIndependentAndUseTheDefaultComparer()
    {
        HashSet<string> source = new(StringComparer.OrdinalIgnoreCase) { "a" };
        foreach (var wrap in s_wrappers)
        {
            var wrapped = wrap(source);
            var set = new Set<string>(wrapped);
            Assert.True(set.Add("A"));
            Assert.Equal(["a", "A"], set);
            Assert.Equal(["a"], new ReadOnlyWrappedSet<string>(wrapped));
            Assert.Equal(["a"], source);
        }

        ValueSet<string> fromReadOnly = new(new ReadOnlyValueSet<string>(new CustomReadOnlyValueSet(source)));
        ReadOnlyValueSet<string> fromMutable = new(new ValueSet<string>(new CustomValueSet(source)));
        Assert.True(fromReadOnly.Add("A"));
        Assert.DoesNotContain("A", (IReadOnlySet<string>)fromMutable);
        Assert.Equal(["a"], fromMutable);
        Assert.Equal(["a"], source);
    }

    [Fact]
    public void Operations_UseTheItemsThatASubclassEnumerates()
    {
        ValueSet<string> set = ["visible"];

        Assert.True(set.SetEquals(new ProjectedValueSet { "hidden" }));
        Assert.False(set.IsSubsetOf(new ProjectedValueSet { "visible" }.Append("other").Skip(1)));
        Assert.Equal(["visible"], new ReadOnlyValueSet<string>(new ProjectedValueSet { "hidden" }));
    }

    [Fact]
    public void Operations_NameANullArgument()
    {
        ISet<string>[] sets = [new Set<string>(), new Set<string>(new SortedSet<string>()), new ValueSet<string>(), new ReadOnlyValueSet<string>()];

        foreach (var set in sets)
        {
            Assert.Throws<ArgumentNullException>("other", () => set.IsProperSubsetOf(null!));
            Assert.Throws<ArgumentNullException>("other", () => set.IsProperSupersetOf(null!));
            Assert.Throws<ArgumentNullException>("other", () => set.IsSubsetOf(null!));
            Assert.Throws<ArgumentNullException>("other", () => set.IsSupersetOf(null!));
            Assert.Throws<ArgumentNullException>("other", () => set.SetEquals(null!));
            Assert.Throws<ArgumentNullException>("other", () => set.Overlaps(null!));

            if (set is not ReadOnlyValueSet<string>)
            {
                Assert.Throws<ArgumentNullException>("other", () => set.ExceptWith(null!));
                Assert.Throws<ArgumentNullException>("other", () => set.IntersectWith(null!));
                Assert.Throws<ArgumentNullException>("other", () => set.SymmetricExceptWith(null!));
                Assert.Throws<ArgumentNullException>("other", () => set.UnionWith(null!));
            }
        }
    }

    [Fact]
    public void Operations_UseTheItemsThatAWrappedSubclassEnumerates()
    {
        ISet<string>[] inner = [new ProjectedHashSet { "hidden" }, new ProjectedSortedSet { "hidden" }];
        ISet<string>[] targets = [new HashSet<string> { "visible" }, new SortedSet<string> { "visible" }];

        foreach (var wrapped in inner)
        {
            foreach (var target in targets)
            {
                var set = new Set<string>(target);
                Assert.True(set.SetEquals(new Set<string>(wrapped)));
                Assert.True(set.IsSubsetOf(new Set<string>(wrapped).AsReadOnly()));
            }

            Assert.Equal(["visible"], new Set<string>((IEnumerable<string>)new Set<string>(wrapped)));
        }
    }

    [Fact]
    public void Copies_HoldTheItemsThatASubclassEnumerates()
    {
        var readOnly = new ProjectedReadOnlyValueSet();

        Assert.Equal(["visible"], new Set<string>((ISet<string>)readOnly));
        Assert.Equal(["visible"], new ReadOnlyValueSet<string>(readOnly));
        Assert.Equal(["visible"], new ValueSet<string>(new ProjectedValueSet { "hidden" }));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExceptWith_RemovesTheItemsThatASubclassEnumerates(bool sorted)
    {
        string[] items = ["hidden", "visible"];
        var set = new Set<string>(sorted ? new SortedSet<string>(items) : new HashSet<string>(items));

        set.ExceptWith(new ProjectedSet { "hidden" });

        Assert.Equal(["hidden"], set);
    }

    private static void ForEachPair(Action<HashSet<string>, HashSet<string>> action)
    {
        foreach (var leftComparer in s_comparers)
        {
            foreach (var rightComparer in s_comparers)
            {
                foreach (var left in s_contents)
                {
                    foreach (var right in s_contents)
                    {
                        action(new(left, leftComparer), new(right, rightComparer));
                    }
                }
            }
        }
    }

    private static bool[] Answers(IReadOnlySet<string> set, IEnumerable<string> other)
    {
        return
        [
            set.IsProperSubsetOf(other), set.IsProperSupersetOf(other), set.IsSubsetOf(other),
            set.IsSupersetOf(other), set.Overlaps(other), set.SetEquals(other),
        ];
    }

    private static bool[] Answers(ISet<string> set, IEnumerable<string> other)
    {
        return
        [
            set.IsProperSubsetOf(other), set.IsProperSupersetOf(other), set.IsSubsetOf(other),
            set.IsSupersetOf(other), set.Overlaps(other), set.SetEquals(other),
        ];
    }

    private sealed class CustomValueSet(HashSet<string> set) : ValueSet<string>(set, noCopy: true);

    private sealed class CustomReadOnlyValueSet(HashSet<string> set) : ReadOnlyValueSet<string>(set, noCopy: true);

    private sealed class ProjectedValueSet : ValueSet<string>, IEnumerable<string>
    {
        IEnumerator<string> IEnumerable<string>.GetEnumerator()
        {
            yield return "visible";
        }
    }

    private sealed class ProjectedHashSet : HashSet<string>, IEnumerable<string>
    {
        IEnumerator<string> IEnumerable<string>.GetEnumerator()
        {
            yield return "visible";
        }
    }

    private sealed class ProjectedSortedSet : SortedSet<string>, IEnumerable<string>
    {
        IEnumerator<string> IEnumerable<string>.GetEnumerator()
        {
            yield return "visible";
        }
    }

    private sealed class ProjectedSet : Set<string>, IEnumerable<string>
    {
        IEnumerator<string> IEnumerable<string>.GetEnumerator()
        {
            yield return "visible";
        }
    }

    private sealed class ProjectedReadOnlyValueSet() : ReadOnlyValueSet<string>(["hidden"], noCopy: true), IEnumerable<string>
    {
        IEnumerator<string> IEnumerable<string>.GetEnumerator()
        {
            yield return "visible";
        }
    }
}
