// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public class EmptySequenceExceptionTests
{
    [Fact]
    public void DefaultConstructor_HasMessage()
    {
        var ex = new EmptySequenceException();
        Assert.NotNull(ex.Message);
        Assert.Contains("Sequence", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void MessageConstructor_SetsMessage()
    {
        var ex = new EmptySequenceException("custom");
        Assert.Equal("custom", ex.Message);
    }

    [Fact]
    public void MessageAndInnerConstructor_SetsBoth()
    {
        var inner = new InvalidOperationException("inner");
        var ex = new EmptySequenceException("custom", inner);
        Assert.Equal("custom", ex.Message);
        Assert.Same(inner, ex.InnerException);
    }

    [Fact]
    public void ThrowIfEmpty_ReadOnlySpan_NonEmpty_DoesNothing()
    {
        EmptySequenceException.ThrowIfEmpty([1, 2, 3]);
    }

    [Fact]
    public void ThrowIfEmpty_ReadOnlySpan_Empty_Throws()
    {
        _ = Assert.Throws<EmptySequenceException>(() => EmptySequenceException.ThrowIfEmpty<int>([]));
    }

    [Fact]
    public void ThrowIfEmpty_ICollection_NonEmpty_DoesNothing()
    {
        EmptySequenceException.ThrowIfEmpty(new[] { 1, 2, 3 });
    }

    [Fact]
    public void ThrowIfEmpty_ICollection_Empty_Throws()
    {
        _ = Assert.Throws<EmptySequenceException>(() => EmptySequenceException.ThrowIfEmpty(Array.Empty<int>()));
    }

    [Fact]
    public void ThrowIfEmpty_ICollection_Null_Throws()
    {
        _ = Assert.Throws<ArgumentNullException>(() => EmptySequenceException.ThrowIfEmpty((ICollection<int>)null!));
    }

    [Fact]
    public void Throw_NoArgs_Throws()
    {
        _ = Assert.Throws<EmptySequenceException>(EmptySequenceException.Throw);
    }

    [Fact]
    public void Throw_Message_SetsMessage()
    {
        var ex = Assert.Throws<EmptySequenceException>(() => EmptySequenceException.Throw("custom"));
        Assert.Equal("custom", ex.Message);
    }

    [Fact]
    public void Throw_MessageAndInner_SetsBoth()
    {
        var inner = new InvalidOperationException("inner");
        var ex = Assert.Throws<EmptySequenceException>(() => EmptySequenceException.Throw("custom", inner));
        Assert.Equal("custom", ex.Message);
        Assert.Same(inner, ex.InnerException);
    }
}
