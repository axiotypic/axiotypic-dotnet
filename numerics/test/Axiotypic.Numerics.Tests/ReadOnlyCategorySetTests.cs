// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.


namespace Axiotypic.Numerics;

public class ReadOnlyCategorySetTests
{
    private static ReadOnlyCategorySet<int> Empty => [];
    private static ReadOnlyCategorySet<int> NonEmpty => [1];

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
