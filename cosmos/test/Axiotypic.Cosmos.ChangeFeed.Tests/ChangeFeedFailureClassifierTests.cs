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
            _classifier.Classify(ChangeFeedItemException.Permanent("Unknown type.")));
        Assert.Equal(
            ChangeFeedItemFailureKind.Transient,
            _classifier.Classify(ChangeFeedItemException.Transient("Busy.", new JsonException())));
    }

    [Fact]
    public void FindsAClassificationInAnInnerException()
    {
        var exception = new InvalidOperationException(
            "Processing failed.", ChangeFeedItemException.Permanent("Unknown type."));

        Assert.Equal(ChangeFeedItemFailureKind.Permanent, _classifier.Classify(exception));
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
