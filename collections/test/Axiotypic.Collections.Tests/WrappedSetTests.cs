// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

public class WrappedSetTests
{
    [Fact]
    public void SetBuilders_AcceptElementsWithoutIEquatable()
    {
        var item = new object();
        WrappedSet<object> set = [item, item];
        ReadOnlyWrappedSet<object> wrapped = [item, item];

        Assert.Same(item, Assert.Single(set));
        Assert.Same(item, Assert.Single(wrapped));
    }

    [Fact]
    public void Create()
    {
        WrappedSet<int> set = [1, 2, 3, 4, 5, 6, 7, 8, 9];
        Assert.Equal(9, set.Count);
        Assert.All(Enumerable.Range(1, 9), i => Assert.Contains(i, set));
    }

    [Fact]
    public void EnumerableConstructor_EnumeratesSourceOnceAndDisposesEnumerator()
    {
        var enumerations = 0;
        var disposals = 0;

        var set = new WrappedSet<int>(Items());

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
        var source = new CaseInsensitiveValueSet(["a"]);
        Assert.All(
            [new WrappedSet<string>(source), new WrappedSet<string>((ISet<string>)source), WrappedSet.Create(source)],
            set =>
            {
                Assert.False(set.Add("A"));
                Assert.True(set.Add("b"));
                Assert.True(set.Remove("a"));
                Assert.Equal(["b"], set);
            });

        Assert.Equal(["a"], source);
        Assert.True(new WrappedSet<int>(ReadOnlyValueSet<int>.Empty).Add(1));
    }

    private sealed class CaseInsensitiveValueSet(IEnumerable<string> items)
        : ReadOnlyValueSet<string>(new(items, StringComparer.OrdinalIgnoreCase), CollectionOwnership.Transfer);

    [Fact]
    public void IsReadOnly_ReflectsMutableBackingSet()
    {
        var set = new WrappedSet<int>();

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

        int[] After(Action<WrappedSet<int>> operation)
        {
            ISet<int> inner = sorted ? new SortedSet<int> { 1, 2, 3 } : new HashSet<int> { 1, 2, 3 };
            var set = new WrappedSet<int>(inner);
            operation(set);
            return [.. set.Order()];
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SetOperations_WithAnotherViewOfTheSameItems(bool sorted)
    {
        Func<WrappedSet<int>, ISet<int>, IEnumerable<int>>[] views =
        [
            (set, _) => set.AsReadOnly(),
            (_, inner) => new WrappedSet<int>(inner),
            (set, _) => new WrappedSet<int>(set),
            (set, _) => new WrappedSet<int>(set).AsReadOnly(),
        ];

        Assert.All(views, view =>
        {
            Assert.Equal([], After(view, (set, other) => set.ExceptWith(other)));
            Assert.Equal([], After(view, (set, other) => set.SymmetricExceptWith(other)));
            Assert.Equal([1, 2, 3], After(view, (set, other) => set.IntersectWith(other)));
            Assert.Equal([1, 2, 3], After(view, (set, other) => set.UnionWith(other)));
        });

        int[] After(Func<WrappedSet<int>, ISet<int>, IEnumerable<int>> view, Action<WrappedSet<int>, IEnumerable<int>> operation)
        {
            ISet<int> inner = sorted ? new SortedSet<int> { 1, 2, 3 } : new HashSet<int> { 1, 2, 3 };
            var set = new WrappedSet<int>(inner);
            operation(set, view(set, inner));
            return [.. set.Order()];
        }
    }

    [Fact]
    public void ExceptWith_RemovesTheItemsOfAnotherSet()
    {
        WrappedSet<int> sorted = new(new SortedSet<int> { 1, 2, 3 });
        sorted.ExceptWith(new WrappedSet<int>([2, 9]));
        Assert.Equal([1, 3], sorted);

        WrappedSet<int> hashed = [1, 2, 3];
        hashed.ExceptWith(new WrappedSet<int>([2, 9]));
        Assert.True(hashed.SetEquals([1, 3]));

        var empty = new WrappedSet<int>();
        empty.ExceptWith([1]);
        empty.ExceptWith(empty);
        Assert.Empty(empty);
        _ = Assert.Throws<ArgumentNullException>("other", () => empty.ExceptWith(null!));

        var unsupported = new WrappedSet<int>((ISet<int>)new System.Collections.ObjectModel.ReadOnlySet<int>(new HashSet<int> { 1 }));
        _ = Assert.Throws<NotSupportedException>(() => unsupported.ExceptWith(unsupported));
        Assert.Equal([1], unsupported);
    }

    private static WrappedSet<int> Empty => [];
    private static WrappedSet<int> NonEmpty => [1];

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
        var set = new WrappedSet<int>();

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
        var set = new WrappedSet<int>();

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
        var set = new WrappedSet<int>();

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
        WrappedSet<int>[] sets = [.. Enumerable.Range(0, 50 * BatchSize).Select(_ => new WrappedSet<int>())];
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
