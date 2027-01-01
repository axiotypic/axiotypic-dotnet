// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.ObjectModel;
using System.Reflection;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// The wrappers pass the set behind another wrapper to <see cref="HashSet{T}"/>. These tests check that each operation
/// still gives the result that <see cref="HashSet{T}"/> gives for the plain items.
/// </summary>
public sealed class SetArgumentTests
{
    private static readonly string[][] s_contents = [[], ["a"], ["A"], ["b"], ["a", "A"], ["a", "b"], ["A", "b"], ["a", "A", "b"]];

    private static readonly StringComparer[] s_comparers = [StringComparer.Ordinal, StringComparer.OrdinalIgnoreCase];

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
        ISet<string>[] sets =
        [
            new Set<string>(), new Set<string>(new SortedSet<string>()), new ValueSet<string>(), new ReadOnlyValueSet<string>(),
            new Set<string>(DispatchProxy.Create<ISet<string>, RecordingProxy>()),
        ];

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
    public void ReadOnlyWrapper_RejectsNullEvenWhenTheInnerSetAcceptsIt()
    {
        var set = new ReadOnlyWrappedSet<string>(DispatchProxy.Create<IReadOnlySet<string>, RecordingProxy>());

        Assert.Throws<ArgumentNullException>("other", () => set.IsProperSubsetOf(null!));
        Assert.Throws<ArgumentNullException>("other", () => set.IsProperSupersetOf(null!));
        Assert.Throws<ArgumentNullException>("other", () => set.IsSubsetOf(null!));
        Assert.Throws<ArgumentNullException>("other", () => set.IsSupersetOf(null!));
        Assert.Throws<ArgumentNullException>("other", () => set.SetEquals(null!));
        Assert.Throws<ArgumentNullException>("other", () => set.Overlaps(null!));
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Queries_UseTheItemsThatAFrameworkSetSubclassEnumerates(bool sorted)
    {
        IEnumerable<string> other = sorted ? new ProjectedSortedSet { "hidden" } : new ProjectedHashSet { "hidden" };
        var set = new Set<string>(sorted ? new SortedSet<string> { "visible" } : new HashSet<string> { "visible" });
        string[] items = ["visible"];
        var expected = Answers((ISet<string>)set, items);

        Assert.Equal(expected, Answers((ISet<string>)set, other));
        Assert.Equal(expected, Answers((IReadOnlySet<string>)set.AsReadOnly(), other));
        Assert.Equal(expected, Answers((ISet<string>)new ValueSet<string>(items), other));
        Assert.Equal(expected, Answers((IReadOnlySet<string>)new ReadOnlyValueSet<string>(items), other));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Changes_UseTheItemsThatAFrameworkSetSubclassEnumerates(bool sorted)
    {
        IEnumerable<string> other = sorted ? new ProjectedSortedSet { "hidden" } : new ProjectedHashSet { "hidden" };
        ISet<string>[] sets = [new Set<string>(sorted ? new SortedSet<string>() : new HashSet<string>()), new ValueSet<string>()];
        foreach (var set in sets)
        {
            set.UnionWith(other);
            Assert.Equal(["visible"], set);
            set.IntersectWith(other);
            Assert.Equal(["visible"], set);
            set.SymmetricExceptWith(other);
            Assert.Empty(set);
        }
    }

    [Fact]
    public void Conversions_UseTheItemsThatAHashSetSubclassEnumerates()
    {
        HashSet<string> source = new ProjectedHashSet { "hidden" };
        Assert.Equal(["visible"], (ReadOnlyValueCollection<string>)source);
        Assert.Equal(["visible"], (ReadOnlyValueSet<string>)source);
    }

    [Fact]
    public void Copies_HoldTheItemsThatASubclassEnumerates()
    {
        var readOnly = new ProjectedReadOnlyValueSet();

        Assert.Equal(["visible"], new Set<string>((ISet<string>)readOnly));
        Assert.Equal(["visible"], new ReadOnlyValueSet<string>(readOnly));
        Assert.Equal(["visible"], new ValueSet<string>(new ProjectedValueSet { "hidden" }));

        IEnumerable<string> source = new ProjectedHashSet { "hidden" };
        Assert.Equal(["visible"], new Set<string>(source));
        Assert.Equal(["visible"], new ReadOnlyWrappedSet<string>(source));
        Assert.Equal(["visible"], new ValueSet<string>(source));
        Assert.Equal(["visible"], new ReadOnlyValueSet<string>(source));

        Assert.Equal(["visible"], new CustomValueSet(new ProjectedHashSet { "hidden" }, CollectionOwnership.Copy));
        Assert.Equal(["visible"], new CustomReadOnlyValueSet(new ProjectedHashSet { "hidden" }, CollectionOwnership.Copy));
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

    [Fact]
    public void Queries_OnASortedRange_GiveTheResultForThePlainItems()
    {
        Func<int[], IEnumerable<int>>[] wrappers =
        [
            items => new SortedSet<int>(items),
            items => new SortedSet<int>(items).GetViewBetween(0, 3),
            items => new Set<int>(new SortedSet<int>(items)),
            items => new Set<int>(new SortedSet<int>(items).GetViewBetween(0, 3)),
            items => new Set<int>(new SortedSet<int>(items)).AsReadOnly(),
            items => new Set<int>(new HashSet<int>(items)),
            items => new ReadOnlyValueSet<int>(items),
        ];

        ForEachSortedRange((source, low, high) =>
        {
            var range = source.GetViewBetween(low, high);
            var expected = new HashSet<int>(range);
            var set = new Set<int>(range);
            var readOnlySet = set.AsReadOnly();

            foreach (var items in Subsets())
            {
                var other = new Set<int>(new SortedSet<int>(items));
                var reverse = Answers((ISet<int>)new HashSet<int>(items), expected);
                Assert.Equal(reverse, Answers((ISet<int>)other, range));
                Assert.Equal(reverse, Answers((IReadOnlySet<int>)other.AsReadOnly(), range));

                var answers = Answers((ISet<int>)expected, items);
                foreach (var wrap in wrappers)
                {
                    Assert.Equal(answers, Answers((ISet<int>)set, wrap(items)));
                    Assert.Equal(answers, Answers((IReadOnlySet<int>)readOnlySet, wrap(items)));
                }
            }
        });
    }

    [Fact]
    public void Removals_CanReadFromTheStorageOfTheSetThatChanges()
    {
        Func<SortedSet<int>, IEnumerable<int>>[] views =
        [
            items => items,
            items => new Set<int>(items),
            items => new Set<int>(items).AsReadOnly(),
            items => new ReadOnlySet<int>(items),
            items => items.Where(item => item != 1),
        ];

        Action<ISet<int>, IEnumerable<int>>[] removals =
        [
            (set, other) => set.ExceptWith(other),
            (set, other) => set.SymmetricExceptWith(other),
            (set, other) => set.IntersectWith(other),
        ];

        ForEachSortedRange((source, low, high) =>
        {
            foreach (var view in views)
            {
                foreach (var remove in removals)
                {
                    // Remove a range from its source, and the items of a range from the range itself.
                    Check(items => items, items => view(items.GetViewBetween(low, high)), remove);
                    Check(items => items.GetViewBetween(low, high), items => view(items.GetViewBetween(low, high)), remove);

                    // A range rejects an item outside it, so give it its source only when that adds nothing.
                    if (source.All(item => item >= low && item <= high))
                    {
                        Check(items => items.GetViewBetween(low, high), view, remove);
                    }
                }
            }

            void Check(
                Func<SortedSet<int>, SortedSet<int>> receiver,
                Func<SortedSet<int>, IEnumerable<int>> argument,
                Action<ISet<int>, IEnumerable<int>> remove)
            {
                var storage = new SortedSet<int>(source);
                var set = new Set<int>(receiver(storage));
                var expected = new HashSet<int>(set);
                remove(expected, argument(storage).ToArray());

                remove(set, argument(storage));
                Assert.Equal(expected.Order(), set.Order());
            }
        });
    }

    [Fact]
    public void Operations_KeepTheStorageOfAReadOnlySetFromAnyOtherSetType()
    {
        IEnumerable<int>[] arguments =
        [
            new ReadOnlyValueSet<int>([7]),
            new Set<int>(new ReadOnlyValueSet<int>([7]).AsEnumerable()).AsReadOnly(),
        ];

        foreach (var argument in arguments)
        {
            var set = DispatchProxy.Create<ISet<int>, RecordingProxy>();
            var wrapper = new Set<int>(set);
            _ = Answers((ISet<int>)wrapper, argument);
            wrapper.IntersectWith(argument);
            wrapper.UnionWith(argument);
            var recorded = ((RecordingProxy)set).Arguments;
            Assert.Equal(8, recorded.Count);
            Assert.All(recorded, other => Assert.Same(argument, other));

            recorded.Clear();
            wrapper.ExceptWith(argument);
            wrapper.SymmetricExceptWith(argument);
            Assert.Equal(2, recorded.Count);
            Assert.All(recorded, other => Assert.IsType<List<int>>(other));

            var readOnlySet = DispatchProxy.Create<IReadOnlySet<int>, RecordingProxy>();
            _ = Answers((IReadOnlySet<int>)new ReadOnlyWrappedSet<int>(readOnlySet), argument);
            recorded = ((RecordingProxy)readOnlySet).Arguments;
            Assert.Equal(6, recorded.Count);
            Assert.All(recorded, other => Assert.Same(argument, other));

            var subclass = new RecordingHashSet();
            _ = new Set<int>((ISet<int>)subclass).SetEquals(argument);
            new Set<int>((ISet<int>)subclass).ExceptWith(argument);
            Assert.Equal(2, subclass.Arguments.Count);
            Assert.All(subclass.Arguments, other => Assert.Same(argument, other));
        }
    }

    private static void ForEachSortedRange(Action<SortedSet<int>, int, int> action)
    {
        foreach (var items in Subsets())
        {
            for (var low = 0; low < 4; low++)
            {
                for (var high = low; high < 4; high++)
                {
                    action([.. items], low, high);
                }
            }
        }
    }

    private static IEnumerable<int[]> Subsets()
    {
        return Enumerable.Range(0, 16).Select(bits => Enumerable.Range(0, 4).Where(item => (bits & (1 << item)) != 0).ToArray());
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

    private static bool[] Answers<T>(IReadOnlySet<T> set, IEnumerable<T> other)
    {
        return
        [
            set.IsProperSubsetOf(other), set.IsProperSupersetOf(other), set.IsSubsetOf(other),
            set.IsSupersetOf(other), set.Overlaps(other), set.SetEquals(other),
        ];
    }

    private static bool[] Answers<T>(ISet<T> set, IEnumerable<T> other)
    {
        return
        [
            set.IsProperSubsetOf(other), set.IsProperSupersetOf(other), set.IsSubsetOf(other),
            set.IsSupersetOf(other), set.Overlaps(other), set.SetEquals(other),
        ];
    }

    private sealed class CustomValueSet(HashSet<string> set, CollectionOwnership ownership = CollectionOwnership.Transfer)
        : ValueSet<string>(set, ownership);

    private sealed class CustomReadOnlyValueSet(HashSet<string> set, CollectionOwnership ownership = CollectionOwnership.Transfer)
        : ReadOnlyValueSet<string>(set, ownership);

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

    private sealed class ProjectedReadOnlyValueSet() : ReadOnlyValueSet<string>(["hidden"], CollectionOwnership.Transfer), IEnumerable<string>
    {
        IEnumerator<string> IEnumerable<string>.GetEnumerator()
        {
            yield return "visible";
        }
    }

    /// <summary>
    /// Implements a set interface and records the sequences that its methods receive.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1852:Seal internal types",
        Justification = "DispatchProxy derives from this class at run time.")]
    private class RecordingProxy : DispatchProxy
    {
        public List<object?> Arguments { get; } = [];

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Arguments.AddRange(args ?? []);
            return targetMethod?.ReturnType == typeof(bool) ? false : null;
        }
    }

    private sealed class RecordingHashSet : HashSet<int>, ISet<int>
    {
        public List<object> Arguments { get; } = [];

        bool ISet<int>.SetEquals(IEnumerable<int> other)
        {
            Arguments.Add(other);
            return false;
        }

        void ISet<int>.ExceptWith(IEnumerable<int> other)
        {
            Arguments.Add(other);
        }
    }
}
