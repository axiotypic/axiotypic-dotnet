// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public class CoverageDataEmptySequenceExceptionTests
{
    private const string DefaultMessage = "Sequence contains no elements.";

    [Fact]
    public void IsANumericsArgumentException()
    {
        _ = Assert.IsAssignableFrom<NumericsArgumentException>(new EmptySequenceException());
    }

    [Fact]
    public void Constructors_UseTheDefaultMessageForANullMessage()
    {
        var inner = new InvalidOperationException("inner");

        Assert.Equal(DefaultMessage, new EmptySequenceException().Message);
        Assert.Equal(DefaultMessage, new EmptySequenceException(null!).Message);
        Assert.Equal(DefaultMessage, new EmptySequenceException(null!, inner).Message);
        Assert.Same(inner, new EmptySequenceException(null!, inner).InnerException);
        Assert.Equal("custom", new EmptySequenceException("custom", inner).Message);
    }

    [Fact]
    public void Throw_UsesTheDefaultMessage()
    {
        var ex = Assert.Throws<EmptySequenceException>(EmptySequenceException.Throw);

        Assert.Equal(DefaultMessage, ex.Message);
    }

    [Fact]
    public void ThrowIfEmpty_Collection_RejectsAnEmptyCollectionOnly()
    {
        ICollection<int> empty = new List<int>();
        ICollection<int> nonEmpty = new List<int> { 1 };

        var ex = Assert.Throws<EmptySequenceException>(() => EmptySequenceException.ThrowIfEmpty(empty));
        var none = Record.Exception(() => EmptySequenceException.ThrowIfEmpty(nonEmpty));

        Assert.Equal(DefaultMessage, ex.Message);
        Assert.Null(none);
    }

    [Fact]
    public void ThrowIfEmpty_Collection_RejectsNull()
    {
        _ = Assert.Throws<ArgumentNullException>(() => EmptySequenceException.ThrowIfEmpty((ICollection<int>)null!));
    }

    [Fact]
    public void ThrowIfEmpty_Span_RejectsAnEmptySpanOnly()
    {
        var ex = Assert.Throws<EmptySequenceException>(static () => EmptySequenceException.ThrowIfEmpty(ReadOnlySpan<int>.Empty));
        var none = Record.Exception(static () => EmptySequenceException.ThrowIfEmpty<int>([1]));

        Assert.Equal(DefaultMessage, ex.Message);
        Assert.Null(none);
    }
}
