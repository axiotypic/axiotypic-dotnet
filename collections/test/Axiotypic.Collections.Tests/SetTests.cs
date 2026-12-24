// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

public class SetTests
{
    [Fact]
    public void SetBuilders_AcceptElementsWithoutIEquatable()
    {
        var item = new object();
        Set<object> set = [item, item];
        ReadOnlyWrappedSet<object> wrapped = [item, item];

        Assert.Same(item, Assert.Single(set));
        Assert.Same(item, Assert.Single(wrapped));
    }

    [Fact]
    public void Create()
    {
        Set<int> set = [1, 2, 3, 4, 5, 6, 7, 8, 9];
        Assert.Equal(9, set.Count);
        Assert.All(Enumerable.Range(1, 9), i => Assert.Contains(i, set));
    }

    [Fact]
    public void EnumerableConstructor_EnumeratesSourceOnceAndDisposesEnumerator()
    {
        var enumerations = 0;
        var disposals = 0;

        var set = new Set<int>(Items());

        Assert.True(set.SetEquals([1, 2, 3]));
        Assert.Equal(1, enumerations);
        Assert.Equal(1, disposals);

        IEnumerable<int> Items()
        {
            enumerations++;
            try
            {
                yield return 1;
                yield return 2;
                yield return 3;
            }
            finally
            {
                disposals++;
            }
        }
    }

    [Fact]
    public void Constructor_CopiesAReadOnlyValueSet()
    {
        var source = new CaseInsensitiveValueSet { "a" };
        Assert.All(
            [new Set<string>(source), new Set<string>((ISet<string>)source), Set.Create(source)],
            set =>
            {
                Assert.False(set.Add("A"));
                Assert.True(set.Add("b"));
                Assert.True(set.Remove("a"));
                Assert.Equal(["b"], set);
            });

        Assert.Equal(["a"], source);
        Assert.True(new Set<int>(ReadOnlyValueSet<int>.Empty).Add(1));
    }

    private sealed class CaseInsensitiveValueSet() : ReadOnlyValueSet<string>(new(StringComparer.OrdinalIgnoreCase), noCopy: true)
    {
        public void Add(string item) => ((ICollection<string>)this).Add(item);
    }

    [Fact]
    public void IsReadOnly_ReflectsMutableBackingSet()
    {
        var set = new Set<int>();

        Assert.False(set.IsReadOnly);
        Assert.True(set.Add(1));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SetOperations_WithTheSetItself(bool sorted)
    {
        Assert.Equal([], After(set => set.ExceptWith(set)));
        Assert.Equal([], After(set => set.SymmetricExceptWith(set)));
        Assert.Equal([1, 2, 3], After(set => set.IntersectWith(set)));
        Assert.Equal([1, 2, 3], After(set => set.UnionWith(set)));

        int[] After(Action<Set<int>> operation)
        {
            ISet<int> inner = sorted ? new SortedSet<int> { 1, 2, 3 } : new HashSet<int> { 1, 2, 3 };
            var set = new Set<int>(inner);
            operation(set);
            return [.. set.Order()];
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SetOperations_WithAnotherViewOfTheSameItems(bool sorted)
    {
        Func<Set<int>, ISet<int>, IEnumerable<int>>[] views =
        [
            (set, _) => set.AsReadOnly(),
            (_, inner) => new Set<int>(inner),
            (set, _) => new Set<int>(set),
            (set, _) => new Set<int>(set).AsReadOnly(),
        ];

        Assert.All(views, view =>
        {
            Assert.Equal([], After(view, (set, other) => set.ExceptWith(other)));
            Assert.Equal([], After(view, (set, other) => set.SymmetricExceptWith(other)));
            Assert.Equal([1, 2, 3], After(view, (set, other) => set.IntersectWith(other)));
            Assert.Equal([1, 2, 3], After(view, (set, other) => set.UnionWith(other)));
        });

        int[] After(Func<Set<int>, ISet<int>, IEnumerable<int>> view, Action<Set<int>, IEnumerable<int>> operation)
        {
            ISet<int> inner = sorted ? new SortedSet<int> { 1, 2, 3 } : new HashSet<int> { 1, 2, 3 };
            var set = new Set<int>(inner);
            operation(set, view(set, inner));
            return [.. set.Order()];
        }
    }

    [Fact]
    public void ExceptWith_RemovesTheItemsOfAnotherSet()
    {
        Set<int> sorted = new(new SortedSet<int> { 1, 2, 3 });
        sorted.ExceptWith(new Set<int>([2, 9]));
        Assert.Equal([1, 3], sorted);

        Set<int> hashed = [1, 2, 3];
        hashed.ExceptWith(new Set<int>([2, 9]));
        Assert.True(hashed.SetEquals([1, 3]));

        var empty = new Set<int>();
        empty.ExceptWith([1]);
        empty.ExceptWith(empty);
        Assert.Empty(empty);
        _ = Assert.Throws<ArgumentNullException>("other", () => empty.ExceptWith(null!));

        var unsupported = new Set<int>((ISet<int>)new System.Collections.ObjectModel.ReadOnlySet<int>(new HashSet<int> { 1 }));
        _ = Assert.Throws<NotSupportedException>(() => unsupported.ExceptWith(unsupported));
        Assert.Equal([1], unsupported);
    }

    private static Set<int> Empty => [];
    private static Set<int> NonEmpty => [1];

    [Fact]  // ∅ ⊆ ∅  → true
    public void Empty_IsSubsetOf_Empty()
    {
        Assert.True(Empty.IsSubsetOf(Empty));
    }

    [Fact]  // ∅ ⊆ {x}  → true
    public void Empty_IsSubsetOf_NonEmpty()
    {
        Assert.True(Empty.IsSubsetOf(NonEmpty));
    }

    [Fact]  // ∅ ⊂ ∅  → false
    public void Empty_IsProperSubsetOf_Empty()
    {
        Assert.False(Empty.IsProperSubsetOf(Empty));
    }

    [Fact]  // ∅ ⊂ {x}  → true
    public void Empty_IsProperSubsetOf_NonEmpty()
    {
        Assert.True(Empty.IsProperSubsetOf(NonEmpty));
    }

    [Fact]  // ∅ ⊇ ∅  → true
    public void Empty_IsSupersetOf_Empty()
    {
        Assert.True(Empty.IsSupersetOf(Empty));
    }

    [Fact]  // ∅ ⊇ {x}  → false
    public void Empty_IsSupersetOf_NonEmpty()
    {
        Assert.False(Empty.IsSupersetOf(NonEmpty));
    }

    [Fact]  // ∅ ⊃ ∅  → false
    public void Empty_IsProperSupersetOf_Empty()
    {
        Assert.False(Empty.IsProperSupersetOf(Empty));
    }

    [Fact]  // ∅ ⊃ {x}  → false
    public void Empty_IsProperSupersetOf_NonEmpty()
    {
        Assert.False(Empty.IsProperSupersetOf(NonEmpty));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Empty_IsSupersetOf_EnumeratesOtherOnce(bool hasItem)
    {
        var enumerations = 0;
        var set = new Set<int>();

        Assert.Equal(!hasItem, set.IsSupersetOf(Items()));
        Assert.Equal(1, enumerations);

        IEnumerable<int> Items()
        {
            Assert.Equal(1, ++enumerations);
            if (hasItem)
            {
                yield return 1;
            }
        }
    }

    [Fact]
    public void Empty_IsProperSubsetOf_EnumeratesEmptyOtherOnce()
    {
        var enumerations = 0;
        var set = new Set<int>();

        Assert.False(set.IsProperSubsetOf(Items()));
        Assert.Equal(1, enumerations);

        IEnumerable<int> Items()
        {
            Assert.Equal(1, ++enumerations);
            yield break;
        }
    }

    [Fact]
    public void Empty_SetQueries_RejectNullOther()
    {
        var set = new Set<int>();

        _ = Assert.Throws<ArgumentNullException>(() => set.IsProperSubsetOf(null!));
        _ = Assert.Throws<ArgumentNullException>(() => set.IsProperSupersetOf(null!));
        _ = Assert.Throws<ArgumentNullException>(() => set.IsSubsetOf(null!));
        _ = Assert.Throws<ArgumentNullException>(() => set.IsSupersetOf(null!));
        _ = Assert.Throws<ArgumentNullException>(() => set.Overlaps(null!));
        _ = Assert.Throws<ArgumentNullException>(() => set.SetEquals(null!));
    }

    [Fact]
    public async Task AsReadOnly_GivesLiveViewsToThreadsThatCallItAtTheSameTime()
    {
        // The threads meet before each batch, so that they stay close together without waiting for every set.
        const int BatchSize = 100;
        Set<int>[] sets = [.. Enumerable.Range(0, 50 * BatchSize).Select(_ => new Set<int>())];
        using var barrier = new Barrier(2);

        var views = await Task.WhenAll(TakeViews(), TakeViews());

        Assert.All(sets, set => Assert.True(set.Add(1)));
        Assert.All(views, threadViews => Assert.DoesNotContain(threadViews, view => view.IsEmpty));

        Task<ReadOnlyWrappedSet<int>[]> TakeViews() => Task.Factory.StartNew(
            () =>
            {
                var taken = new ReadOnlyWrappedSet<int>[sets.Length];
                for (var i = 0; i < sets.Length; i++)
                {
                    // The limit ends the test if the other thread fails.
                    if (i % BatchSize == 0)
                    {
                        Assert.True(barrier.SignalAndWait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
                    }

                    taken[i] = sets[i].AsReadOnly();
                }

                return taken;
            }, TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }
}
