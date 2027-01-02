// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;
using System.Text.Json;
using Microsoft.Azure.Cosmos;

namespace Axiotypic.Cosmos.ChangeFeed.Tests;

public sealed class ChangeFeedFailureClassifierTests
{
    private readonly ChangeFeedFailureClassifier _classifier = ChangeFeedFailureClassifier.Default;

    [Fact]
    public void AcceptsTheProcessorsOwnClassification()
    {
        Assert.Equal(
            ChangeFeedItemFailureKind.Permanent,
            _classifier.Classify(ChangeFeedItemException.CreatePermanent("Unknown type.")));
        Assert.Equal(
            ChangeFeedItemFailureKind.Transient,
            _classifier.Classify(ChangeFeedItemException.CreateTransient("Busy.", new JsonException())));
    }

    [Fact]
    public void FindsAClassificationInAnInnerException()
    {
        var exception = new InvalidOperationException(
            "Processing failed.", ChangeFeedItemException.CreatePermanent("Unknown type."));

        Assert.Equal(ChangeFeedItemFailureKind.Permanent, _classifier.Classify(exception));
    }

    [Fact]
    public void TreatsAMixedAggregateAsTransientInEitherOrder()
    {
        var permanent = ChangeFeedItemException.CreatePermanent("Invalid order.");
        var timeout = new TimeoutException();

        Assert.Equal(
            ChangeFeedItemFailureKind.Transient, _classifier.Classify(new AggregateException(permanent, timeout)));
        Assert.Equal(
            ChangeFeedItemFailureKind.Transient, _classifier.Classify(new AggregateException(timeout, permanent)));
    }

    [Fact]
    public void TreatsAnAggregateOfTransientFailuresAsTransient()
    {
        var aggregate = new AggregateException(ChangeFeedItemException.CreateTransient("Busy."), new TimeoutException());

        Assert.Equal(ChangeFeedItemFailureKind.Transient, _classifier.Classify(aggregate));
    }

    [Fact]
    public void RecognizesPermanentCausesThroughWrappersAndNestedAggregates()
    {
        var refused = new CosmosException(
            "Refused.", HttpStatusCode.BadRequest, subStatusCode: 0, activityId: "", requestCharge: 0);
        var nested = new AggregateException(ChangeFeedItemException.CreatePermanent("Invalid order."), refused);
        var wrapped = new InvalidOperationException("Processing failed.", nested);
        var aggregate = new AggregateException(wrapped, nested);

        Assert.Equal(ChangeFeedItemFailureKind.Permanent, _classifier.Classify(aggregate));
    }

    [Fact]
    public void TreatsAnEmptyAggregateAsTransientEvenAlongsideAPermanentCause()
    {
        var empty = new AggregateException();
        var aggregate = new AggregateException(ChangeFeedItemException.CreatePermanent("Invalid order."), empty);

        Assert.Equal(ChangeFeedItemFailureKind.Transient, _classifier.Classify(empty));
        Assert.Equal(ChangeFeedItemFailureKind.Transient, _classifier.Classify(aggregate));
    }

    [Fact]
    public void RetriesAnUnknownCauseInAWrappedNestedAggregate()
    {
        var permanent = ChangeFeedItemException.CreatePermanent("Invalid order.");
        var nested = new AggregateException(permanent, new InvalidOperationException());
        var wrapped = new InvalidOperationException("Processing failed.", new AggregateException(permanent, nested));

        Assert.Equal(ChangeFeedItemFailureKind.Transient, _classifier.Classify(wrapped));
    }

    [Fact]
    public void HonorsAnExplicitClassificationEvenWhenTheAggregateDisagrees()
    {
        var permanent = ChangeFeedItemException.CreatePermanent(
            "Invalid order.", new AggregateException(new TimeoutException()));
        var transient = ChangeFeedItemException.CreateTransient("Busy.", new AggregateException(permanent));

        Assert.Equal(ChangeFeedItemFailureKind.Permanent, _classifier.Classify(permanent));
        Assert.Equal(ChangeFeedItemFailureKind.Transient, _classifier.Classify(transient));
        Assert.Equal(
            ChangeFeedItemFailureKind.Transient, _classifier.Classify(new AggregateException(permanent, transient)));
    }

    [Fact]
    public void TreatsMalformedJsonAsTransient()
    {
        // It can come from the response of a system that is failing.
        Assert.Equal(ChangeFeedItemFailureKind.Transient, _classifier.Classify(new JsonException()));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, ChangeFeedItemFailureKind.Permanent)]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, ChangeFeedItemFailureKind.Permanent)]
    [InlineData(HttpStatusCode.UnsupportedMediaType, ChangeFeedItemFailureKind.Permanent)]
    [InlineData(HttpStatusCode.Unauthorized, ChangeFeedItemFailureKind.Transient)]
    [InlineData(HttpStatusCode.Forbidden, ChangeFeedItemFailureKind.Transient)]
    [InlineData(HttpStatusCode.TooManyRequests, ChangeFeedItemFailureKind.Transient)]
    [InlineData(HttpStatusCode.ServiceUnavailable, ChangeFeedItemFailureKind.Transient)]
    public void ClassifiesCosmosErrorsByStatus(HttpStatusCode status, ChangeFeedItemFailureKind expected)
    {
        var exception = new CosmosException("Refused.", status, subStatusCode: 0, activityId: "", requestCharge: 0);

        Assert.Equal(expected, _classifier.Classify(exception));
    }

    [Fact]
    public void TreatsAnythingElseAsTransient()
    {
        Assert.Equal(ChangeFeedItemFailureKind.Transient, _classifier.Classify(new TimeoutException()));
        Assert.Equal(ChangeFeedItemFailureKind.Transient, _classifier.Classify(new InvalidOperationException()));
        Assert.Equal(ChangeFeedItemFailureKind.Transient, _classifier.Classify(new IOException()));
    }
}
