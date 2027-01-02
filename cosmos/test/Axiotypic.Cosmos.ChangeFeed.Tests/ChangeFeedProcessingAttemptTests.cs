// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;

namespace Axiotypic.Cosmos.ChangeFeed.Tests;

public sealed class ChangeFeedProcessingAttemptTests
{
    private const string Stored =
        """{"attempt":1,"at":"2026-08-01T12:00:00+00:00","kind":"permanent","error_type":"Error","error":"No total."}""";

    // Quarantine records that earlier versions stored have this form.
    [Fact]
    public void TheStoredNamesStayTheSame()
    {
        var attempt = JsonSerializer.Deserialize<ChangeFeedProcessingAttempt>(Stored)!;

        Assert.Equal(new DateTimeOffset(2026, 8, 1, 12, 0, 0, TimeSpan.Zero), attempt.FailedAt);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(Stored), JsonSerializer.SerializeToNode(attempt)));
    }

#pragma warning disable CS0618 // This test is of the obsolete name.
    [Fact]
    public void TheObsoleteNameHasTheSameTime()
    {
        var attempt = JsonSerializer.Deserialize<ChangeFeedProcessingAttempt>(Stored)!;

        Assert.Equal(attempt.FailedAt, attempt.At);
    }
#pragma warning restore CS0618
}
