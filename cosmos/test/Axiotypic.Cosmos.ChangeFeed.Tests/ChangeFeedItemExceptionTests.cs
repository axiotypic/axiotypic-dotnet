// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.ChangeFeed.Tests;

public sealed class ChangeFeedItemExceptionTests
{
    // The arguments are named and out of order, because a change to either name would break callers.
    [Fact]
    public void CreatePermanentKeepsTheReasonAndTheInnerException()
    {
        var inner = new FormatException();

        var exception = ChangeFeedItemException.CreatePermanent(innerException: inner, reason: "The order has no total.");

        Assert.Equal(ChangeFeedItemFailureKind.Permanent, exception.Kind);
        Assert.Equal("The order has no total.", exception.Message);
        Assert.Same(inner, exception.InnerException);
    }

    [Fact]
    public void CreateTransientKeepsTheReasonAndTheInnerException()
    {
        var inner = new TimeoutException();

        var exception = ChangeFeedItemException.CreateTransient(innerException: inner, reason: "The service is busy.");

        Assert.Equal(ChangeFeedItemFailureKind.Transient, exception.Kind);
        Assert.Equal("The service is busy.", exception.Message);
        Assert.Same(inner, exception.InnerException);
    }

    [Fact]
    public void TheInnerExceptionIsOptional()
    {
        Assert.Null(ChangeFeedItemException.CreatePermanent("The order has no total.").InnerException);
        Assert.Null(ChangeFeedItemException.CreateTransient("The service is busy.").InnerException);
    }
}
