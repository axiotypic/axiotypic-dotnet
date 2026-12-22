// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Azure.Cosmos;

namespace Axiotypic.Cosmos.ChangeFeed.Tests;

public sealed class CosmosChangeFeedQuarantineStoreTests : IDisposable
{
    private readonly InMemoryCosmosGateway _gateway = new();
    private readonly CosmosClient _client;
    private readonly CosmosChangeFeedQuarantineStore _store;

    public CosmosChangeFeedQuarantineStoreTests()
    {
        _ = _gateway.AddContainer("quarantine", "/partition");
        _client = _gateway.CreateClient();
        _store = new CosmosChangeFeedQuarantineStore(_client.GetContainer("shop", "quarantine"));
    }

    [Fact]
    public async Task StoresARecordInTheSameFormWhateverSerializerTheClientHas()
    {
        const string Expected =
            """
            {
              "id": "orders-search-83d34f5108693e8375c17ddd0b957de923425b4a14ccce55061c0448c9cdcfff",
              "partition": "customer-1",
              "_t": "change_feed.quarantined",
              "processor": "orders-search",
              "processor_version": "2026.1",
              "source": {
                "database": "shop",
                "container": "orders",
                "partition": "customer-1",
                "id": "order-1",
                "etag": "\"etag-1\"",
                "ts": "2026-08-01T10:00:00+00:00",
                "document_type": "order.placed",
                "document_version": null,
                "lease_token": "0"
              },
              "reason": "It can't be processed.",
              "first_failure": "2026-08-02T12:00:00+00:00",
              "last_failure": "2026-08-02T12:00:00+00:00",
              "quarantined": "2026-08-02T12:00:00+00:00",
              "attempts": [
                {
                  "attempt": 1,
                  "at": "2026-08-02T12:00:00+00:00",
                  "kind": "permanent",
                  "error_type": "System.NotSupportedException",
                  "error": "It can't be processed."
                }
              ],
              "document": { "id": "order-1", "partition": "customer-1", "note": "café" },
              "document_sha256": "HASH"
            }
            """;

        var record = Record("café", day: 2, leaseToken: "0");
        var expected = JsonNode.Parse(Expected.Replace("HASH", record.DocumentHash, StringComparison.Ordinal))!;

        foreach (var configure in new Action<CosmosClientOptions>?[]
        {
            null,
            options => options.UseSystemTextJsonSerializerWithOptions = new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.KebabCaseUpper,
            },
        })
        {
            using var gateway = new InMemoryCosmosGateway();
            _ = gateway.AddContainer("quarantine", "/partition");
            using var client = gateway.CreateClient(configure);

            await new CosmosChangeFeedQuarantineStore(client.GetContainer("shop", "quarantine"))
                .QuarantineAsync(record, TestContext.Current.CancellationToken);

            Assert.Equal(expected.ToJsonString(), Assert.Single(gateway.Read("quarantine")).ToJsonString());
        }
    }

    [Fact]
    public async Task AcceptsARecordOfTheSameDocumentAndDoesNotReplaceIt()
    {
        await QuarantineAsync(Record("plain", day: 1, leaseToken: "old"));
        var stored = Assert.Single(_gateway.Read("quarantine")).ToJsonString();

        await QuarantineAsync(Record(
            "plain",
            day: 2,
            leaseToken: "new",
            processorVersion: "2026.2",
            reason: "A later version explains this failure differently."));

        Assert.Equal(stored, Assert.Single(_gateway.Read("quarantine")).ToJsonString());
        Assert.DoesNotContain(_gateway.Requests, request => request.StartsWith("PUT", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task AcceptsARecordThatLeftOutTheDocument(bool firstLeavesOut, bool secondLeavesOut)
    {
        await QuarantineAsync(Record("plain", day: 1, leaseToken: "0", leaveOutDocument: firstLeavesOut));
        await QuarantineAsync(Record("plain", day: 2, leaseToken: "0", leaveOutDocument: secondLeavesOut));

        _ = Assert.Single(_gateway.Read("quarantine"));
    }

    [Fact]
    public async Task AcceptsADocumentThatStoringItEscapedDifferently()
    {
        // The escape is not kept, so the stored body no longer has the hash beside it.
        var record = Record("caf\\u00e9", day: 1, leaseToken: "0");
        await QuarantineAsync(record);

        var stored = Assert.Single(_gateway.Read("quarantine"));
        Assert.NotEqual(record.DocumentHash, Hash(stored["document"]!.ToJsonString()));

        await QuarantineAsync(Record("caf\\u00e9", day: 2, leaseToken: "0"));
    }

    [Fact]
    public async Task RefusesEquivalentJsonWithADifferentHash()
    {
        await QuarantineAsync(Record("café", day: 1, leaseToken: "0"));

        await AssertRefusesAsync(Record("caf\\u00e9", day: 2, leaseToken: "0"));
    }

    [Fact]
    public async Task RefusesARecordOfADifferentDocument()
    {
        await QuarantineAsync(Record("someone else's", day: 1, leaseToken: "0"));

        await AssertRefusesAsync(Record("plain", day: 2, leaseToken: "0"));
    }

    [Fact]
    public async Task RefusesAMatchingHashBesideADifferentDocument()
    {
        var candidate = Record("plain", day: 2, leaseToken: "0");
        await QuarantineAsync(Record("different", day: 1, leaseToken: "0", hash: candidate.DocumentHash));

        await AssertRefusesAsync(candidate);
    }

    [Fact]
    public async Task ThrowsWhenCosmosRefusesTheRecord()
    {
        _gateway.Intercept = request => request.Method == HttpMethod.Post
            ? InMemoryCosmosGateway.Respond(HttpStatusCode.Forbidden)
            : null;

        var exception = await Assert.ThrowsAsync<CosmosException>(
            () => QuarantineAsync(Record("plain", day: 1, leaseToken: "0")));

        Assert.Equal(HttpStatusCode.Forbidden, exception.StatusCode);
    }

    public void Dispose()
    {
        _client.Dispose();
        _gateway.Dispose();
    }

    private Task QuarantineAsync(QuarantinedChangeFeedItem record)
    {
        return _store.QuarantineAsync(record, TestContext.Current.CancellationToken).AsTask();
    }

    private async Task AssertRefusesAsync(QuarantinedChangeFeedItem record)
    {
        var exception = await Assert
            .ThrowsAsync<InvalidOperationException>(() => QuarantineAsync(record))
            .ConfigureAwait(false);

        Assert.Contains("different record", exception.Message, StringComparison.Ordinal);

        // The feed stalls rather than skip the item.
        Assert.Equal(ChangeFeedItemFailureKind.Transient, ChangeFeedFailureClassifier.Default.Classify(exception));
    }

    private static string Hash(string json)
    {
        return QuarantinedChangeFeedItem.ComputeDocumentHash(JsonElement.Parse(json));
    }

    private static QuarantinedChangeFeedItem Record(
        string note,
        int day,
        string leaseToken,
        string processorVersion = "2026.1",
        string reason = "It can't be processed.",
        bool leaveOutDocument = false,
        string? hash = null)
    {
        var at = new DateTimeOffset(2026, 8, day, 12, 0, 0, TimeSpan.Zero);
        var document = JsonElement.Parse(
            $$"""{"id":"order-1","partition":"customer-1","note":"{{note}}"}""");

        var source = new ChangeFeedItemProvenance
        {
            DatabaseName = "shop",
            ContainerName = "orders",
            Partition = "customer-1",
            Id = "order-1",
            ETag = "\"etag-1\"",
            Timestamp = new DateTimeOffset(2026, 8, 1, 10, 0, 0, TimeSpan.Zero),
            DocumentType = "order.placed",
            LeaseToken = leaseToken,
        };

        return new QuarantinedChangeFeedItem
        {
            Id = QuarantinedChangeFeedItem.CreateId("orders-search", source),
            Partition = source.Partition,
            Processor = "orders-search",
            ProcessorVersion = processorVersion,
            Source = source,
            Reason = reason,
            FirstFailure = at,
            LastFailure = at,
            Quarantined = at,
            Attempts =
            [
                new ChangeFeedProcessingAttempt
                {
                    Attempt = 1,
                    At = at,
                    Kind = ChangeFeedItemFailureKind.Permanent,
                    ErrorType = typeof(NotSupportedException).FullName!,
                    Error = reason,
                },
            ],
            Document = leaveOutDocument ? null : document,
            DocumentTruncated = leaveOutDocument,
            DocumentHash = hash ?? QuarantinedChangeFeedItem.ComputeDocumentHash(document),
        };
    }
}
