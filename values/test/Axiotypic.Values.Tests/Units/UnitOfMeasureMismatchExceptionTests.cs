// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.Units;

namespace Axiotypic.Values.Tests.Units;

public class UnitOfMeasureMismatchExceptionTests
{
    [Fact]
    public void Default_Constructor_Succeeds()
    {
        var ex = new UnitOfMeasureMismatchException();
        Assert.NotNull(ex.Message);
    }

    [Fact]
    public void Message_Constructor_SetsMessage()
    {
        var ex = new UnitOfMeasureMismatchException("oops");
        Assert.Equal("oops", ex.Message);
    }

    [Fact]
    public void MessageAndInner_Constructor_SetsBoth()
    {
        var inner = new InvalidOperationException("inner");
        var ex = new UnitOfMeasureMismatchException("oops", inner);
        Assert.Equal("oops", ex.Message);
        Assert.Same(inner, ex.InnerException);
    }

    [Fact]
    public void MessageDataSourceAndInner_Constructor_SetsMessageAndInner()
    {
        var inner = new InvalidOperationException("inner");
        var ex = new UnitOfMeasureMismatchException("oops", "source", inner);
        Assert.Equal("oops", ex.Message);
        Assert.Same(inner, ex.InnerException);
    }

    [Fact]
    public void Type_DerivesFromInvalidOperationException()
    {
        var ex = new UnitOfMeasureMismatchException();
        _ = Assert.IsAssignableFrom<InvalidOperationException>(ex);
    }
}
