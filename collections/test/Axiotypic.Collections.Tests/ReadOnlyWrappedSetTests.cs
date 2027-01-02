// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

public class ReadOnlyWrappedSetTests
{
    [Fact]
    public void Views_TrackAnInitiallyEmptySetAndPreserveItsComparer()
    {
        var inner = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var wrapped = ReadOnlyWrappedSet.Create(inner);
        var set = new WrappedSet<string>(inner);
        var view = set.AsReadOnly();

        _ = set.Add("one");
        Assert.True(wrapped.Contains("ONE"));
        Assert.True(view.Contains("ONE"));
        set.Clear();
        Assert.Empty(view);
    }

    [Fact]
    public void Create()
    {
        ReadOnlyWrappedSet<int> set = [1, 2, 3, 4, 5, 6, 7, 8, 9];
        Assert.Equal(9, set.Count);
        Assert.True(set.SetEquals(Enumerable.Range(1, 9)));
    }

    [Fact]
    public void EnumerableConstructor_EnumeratesSourceOnceAndDisposesEnumerator()
    {
        var enumerations = 0;
        var disposals = 0;

        var set = new ReadOnlyWrappedSet<int>(Items());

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

    private static ReadOnlyWrappedSet<int> Empty => [];
    private static ReadOnlyWrappedSet<int> NonEmpty => [1];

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
}
