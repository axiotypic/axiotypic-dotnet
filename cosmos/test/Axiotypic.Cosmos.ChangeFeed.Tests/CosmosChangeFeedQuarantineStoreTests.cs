// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Logging.Abstractions;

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
    public async Task AcceptsARewrittenDocumentAfterTheSizeLimitIsLowered()
    {
        var document = JsonElement.Parse("""{ "id": "order-1", "partition": "customer-1", "note": "caf\u00e9" }""");
        var options = new ChangeFeedHostOptions { DatabaseName = "shop", SourceContainerName = "orders" };

        await QuarantineAsync(document, options);

        var stored = Assert.Single(_gateway.Read("quarantine"));
        Assert.NotEqual((string)stored["document_sha256"]!, Hash(stored["document"]!.ToJsonString()));

        options.MaxQuarantinedDocumentBytes = 16;
        await QuarantineAsync(document, options);

        Assert.Equal(stored.ToJsonString(), Assert.Single(_gateway.Read("quarantine")).ToJsonString());
    }

    // The feed adds _lsn to the document. A limit of zero leaves the document out of the record, and storing the escape
    // changes the document.
    [Theory]
    [InlineData("plain", 1000, 1000)]
    [InlineData("plain", 0, 0)]
    [InlineData("caf\\u00e9", 1000, 1000)]
    [InlineData("caf\\u00e9", 1000, 0)]
    [InlineData("caf\\u00e9", 0, 1000)]
    public async Task AcceptsTheSameDocumentWithAnotherSequenceNumber(string note, int firstLimit, int secondLimit)
    {
        await QuarantineAsync(Delivered(note, lsn: 7), Limit(firstLimit));
        var stored = Assert.Single(_gateway.Read("quarantine")).ToJsonString();

        await QuarantineAsync(Delivered(note, lsn: 1234), Limit(secondLimit));

        Assert.Equal(stored, Assert.Single(_gateway.Read("quarantine")).ToJsonString());

        static ChangeFeedHostOptions Limit(int bytes) => new()
        {
            DatabaseName = "shop",
            SourceContainerName = "orders",
            MaxQuarantinedDocumentBytes = bytes,
        };
    }

    [Fact]
    public async Task RefusesADifferentDocumentWithAnotherSequenceNumber()
    {
        var options = new ChangeFeedHostOptions { DatabaseName = "shop", SourceContainerName = "orders" };
        await QuarantineAsync(Delivered("one", lsn: 7), options);

        _ = await Assert.ThrowsAsync<InvalidOperationException>(
            () => QuarantineAsync(Delivered("two", lsn: 8), options));
    }

    // Each of these characters is 4 bytes in the feed and 12 in a record, where it is escaped.
    [Theory]
    [InlineData("note", 100_000, int.MaxValue, true)]
    [InlineData("note", 200_000, int.MaxValue, false)]
    [InlineData("_t", 200_000, int.MaxValue, false)]
    [InlineData("_t", 200_000, ChangeFeedHostOptions.DefaultMaxQuarantinedDocumentBytes, false)]
    public async Task StoresARecordOfADocumentThatGrowsWhenItIsWritten(
        string property, int characters, int maxDocumentBytes, bool kept)
    {
        var text = string.Concat(Enumerable.Repeat("\U0001F600", characters));
        var document = JsonElement.Parse(
            $$"""{ "id": "order-1", "partition": "customer-1", "{{property}}": "{{text}}" }""");

        await QuarantineAsync(document, new ChangeFeedHostOptions
        {
            DatabaseName = "shop",
            SourceContainerName = "orders",
            MaxQuarantinedDocumentBytes = maxDocumentBytes,
        });

        var stored = Assert.Single(_gateway.Read("quarantine"));
        Assert.Equal(kept, stored.ContainsKey("document"));
        Assert.Equal(!kept, stored.ContainsKey("document_truncated"));
        Assert.Equal(QuarantinedChangeFeedItem.ComputeDocumentHash(document), (string)stored["document_sha256"]!);
    }

    [Fact]
    public async Task StoresARecordOfTheMostAttemptsAndTheLongestMessages()
    {
        // Every character of the messages takes six bytes.
        var message = new string('\u0001', 5000);
        var processor = new ScriptedItemProcessor
        {
            Fallback = _ => ChangeFeedItemException.Permanent(message),
        };

        for (var attempt = 1; attempt < 100; attempt++)
        {
            _ = processor.ThenThrows(new TimeoutException(message));
        }

        await QuarantineAsync(
            TestDocuments.Order("order-1", type: string.Concat(Enumerable.Repeat(@"\u0001", 5000))),
            new ChangeFeedHostOptions
            {
                DatabaseName = "shop",
                SourceContainerName = "orders",
                MaxAttempts = 100,
                RetryDelay = TimeSpan.Zero,
            },
            processor);

        var stored = Assert.Single(_gateway.Read("quarantine"));
        Assert.Equal(100, stored["attempts"]!.AsArray().Count);
        Assert.True(stored.ContainsKey("document"));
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

    [Theory]
    [InlineData("database", "\"another\"")]
    [InlineData("container", "\"another\"")]
    [InlineData("partition", "\"another\"")]
    [InlineData("id", "\"another\"")]
    [InlineData("etag", "null")]
    [InlineData("ts", "\"2026-08-01T10:00:01+00:00\"")]
    [InlineData("document_type", "null")]
    [InlineData("document_version", "2")]
    public async Task RefusesARecordOfADifferentSource(string property, string json)
    {
        await QuarantineAsync(Record("plain", day: 1, leaseToken: "0"));

        var stored = Assert.Single(_gateway.Read("quarantine"));
        stored["source"]![property] = JsonNode.Parse(json);
        _gateway.Write("quarantine", stored.ToJsonString());

        await AssertRefusesAsync(Record("plain", day: 2, leaseToken: "0"));
    }

    [Fact]
    public async Task RefusesARecordWithoutASource()
    {
        await QuarantineAsync(Record("plain", day: 1, leaseToken: "0"));

        var stored = Assert.Single(_gateway.Read("quarantine"));
        stored["source"] = null;
        _gateway.Write("quarantine", stored.ToJsonString());

        await AssertRefusesAsync(Record("plain", day: 2, leaseToken: "0"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RefusesAMatchingHashBesideADifferentDocument(bool leaveOutDocument)
    {
        var candidate = Record("plain", day: 2, leaseToken: "0", leaveOutDocument: leaveOutDocument);
        await QuarantineAsync(Record("different", day: 1, leaseToken: "0"));

        // The store refuses such a record, so change the one that it wrote.
        var stored = Assert.Single(_gateway.Read("quarantine"));
        stored["document_sha256"] = candidate.DocumentHash;
        _gateway.Write("quarantine", stored.ToJsonString());

        await AssertRefusesAsync(candidate);
    }

    [Theory]
    [InlineData("""{"id":"a","partition":"p"}""")]
    [InlineData("""{ "id": "a", "partition": "p" }""")]
    [InlineData("""{"id":"a","partition":"p","note":"caf\u00e9"}""")]
    [InlineData("""{ "id": "a", "note": "\u003c", "_lsn": 7, "partition": "p" }""")]
    [InlineData("[1, 2]")]
    public async Task ACallersRecordCanArriveAgain(string json)
    {
        var document = JsonElement.Parse(json);
        var hash = QuarantinedChangeFeedItem.ComputeDocumentHash(document);

        foreach (var record in new[]
        {
            CallersRecord(document, hash: null),
            CallersRecord(document, hash: string.Empty),
            CallersRecord(document, hash),
            CallersRecord(document: null, hash),
        })
        {
            using var gateway = new InMemoryCosmosGateway();
            _ = gateway.AddContainer("quarantine", "/partition");
            using var client = gateway.CreateClient();
            var store = new CosmosChangeFeedQuarantineStore(client.GetContainer("shop", "quarantine"));

            await store.QuarantineAsync(record, TestContext.Current.CancellationToken);
            var stored = Assert.Single(gateway.Read("quarantine")).ToJsonString();
            await store.QuarantineAsync(record, TestContext.Current.CancellationToken);

            Assert.Equal(stored, Assert.Single(gateway.Read("quarantine")).ToJsonString());
            Assert.Equal(hash, (string?)JsonNode.Parse(stored)!["document_sha256"]);
        }
    }

    [Fact]
    public async Task ComputingTheHashDoesNotChangeTheCallersRecord()
    {
        var record = CallersRecord(JsonElement.Parse("""{ "id": "a" }"""), hash: null);

        await QuarantineAsync(record);

        Assert.Null(record.DocumentHash);
    }

    [Theory]
    [InlineData("neither", "either Document or DocumentTruncated")]
    [InlineData("both", "either Document or DocumentTruncated")]
    [InlineData("null document", "document is null")]
    [InlineData("undefined document", "document is null")]
    [InlineData("no hash", "ComputeDocumentHash")]
    [InlineData("short hash", "ComputeDocumentHash")]
    [InlineData("uppercase hash", "ComputeDocumentHash")]
    [InlineData("hash of another document", "ComputeDocumentHash")]
    [InlineData("invalid text in the source", "written as JSON")]
    [InlineData("invalid text in the document", "written as JSON")]
    [InlineData("no source", "written as JSON")]
    public async Task RefusesANewRecordThatItCouldNotRecognize(string fault, string expected)
    {
        var document = JsonElement.Parse("""{"id":"a","partition":"p"}""");
        var hash = QuarantinedChangeFeedItem.ComputeDocumentHash(document);

        var record = fault switch
        {
            "neither" => CallersRecord(document: null, hash, truncated: false),
            "both" => CallersRecord(document, hash, truncated: true),
            "null document" => CallersRecord(JsonElement.Parse("null"), hash: null),
            "undefined document" => CallersRecord(default(JsonElement), hash: null),
            "no hash" => CallersRecord(document: null, hash: null),
            "short hash" => CallersRecord(document: null, hash[1..]),
            "uppercase hash" => CallersRecord(document, hash.ToUpperInvariant()),
            "hash of another document" => CallersRecord(document, Hash("{}")),
            "invalid text in the source" => CallersRecord(document, hash, sourceId: "a\uD800"),
            "invalid text in the document" => CallersRecord(JsonElement.Parse("""{"id":"\uD800"}"""), hash: null),
            _ => CallersRecord(document, hash, hasSource: false),
        };

        var exception = await Assert.ThrowsAsync<ArgumentException>("item", () => QuarantineAsync(record));

        Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
        Assert.Empty(_gateway.Read("quarantine"));
        Assert.DoesNotContain(_gateway.Requests, request => request.Contains("/dbs/", StringComparison.Ordinal));
    }

    // Version 0.27.0 stored these without a hash, so the feed could never store the record again.
    [Theory]
    [InlineData("""{ "id": "a", "partition": "p" }""", true)]
    [InlineData("""{"id":"a","partition":"p"}""", true)]
    [InlineData("""{"id":"a","partition":"another"}""", false)]
    public async Task ComparesTheBodyOfAnOlderRecordWithoutAHash(string json, bool isSame)
    {
        await QuarantineAsync(CallersRecord(JsonElement.Parse("""{ "id": "a", "partition": "p" }"""), hash: null));
        var stored = Assert.Single(_gateway.Read("quarantine"));
        _ = stored.Remove("document_sha256");
        _gateway.Write("quarantine", stored.ToJsonString());
        var before = Assert.Single(_gateway.Read("quarantine")).ToJsonString();

        var candidate = CallersRecord(JsonElement.Parse(json), hash: null);

        if (isSame)
        {
            await QuarantineAsync(candidate);
        }
        else
        {
            await AssertRefusesAsync(candidate);
        }

        Assert.Equal(before, Assert.Single(_gateway.Read("quarantine")).ToJsonString());
    }

    // Nothing in the older record says which document it is about.
    [Fact]
    public async Task RefusesAnOlderRecordWithNeitherADocumentNorAHash()
    {
        await QuarantineAsync(Record("plain", day: 1, leaseToken: "0", leaveOutDocument: true));
        var stored = Assert.Single(_gateway.Read("quarantine"));
        _ = stored.Remove("document_sha256");
        _gateway.Write("quarantine", stored.ToJsonString());

        await AssertRefusesAsync(Record("plain", day: 2, leaseToken: "0"));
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

    private static JsonElement Delivered(string note, int lsn)
    {
        return JsonElement.Parse(
            $$"""{"id":"order-1","partition":"customer-1","note":"{{note}}","_etag":"e","_ts":1,"_lsn":{{lsn}}}""");
    }

    private static string Hash(string json)
    {
        return QuarantinedChangeFeedItem.ComputeDocumentHash(JsonElement.Parse(json));
    }

    private async Task QuarantineAsync(
        JsonElement document,
        ChangeFeedHostOptions options,
        ScriptedItemProcessor? processor = null)
    {
        processor ??= new ScriptedItemProcessor { Fallback = _ => ChangeFeedItemException.Permanent("Unknown type.") };

        var batches = new ChangeFeedBatchProcessor(
            "orders-search",
            options,
            _store,
            ChangeFeedFailureClassifier.Default,
            new RecordingChangeFeedMetrics(),
            TimeProvider.System,
            NullLogger.Instance);

        await batches
            .ProcessBatchAsync(processor, "0", [document], TestContext.Current.CancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Creates a record with public members only, as an application does.
    /// </summary>
    private static QuarantinedChangeFeedItem CallersRecord(
        JsonElement? document,
        string? hash,
        bool? truncated = null,
        string sourceId = "a",
        bool hasSource = true)
    {
        var source = new ChangeFeedItemProvenance
        {
            DatabaseName = "shop",
            ContainerName = "orders",
            Partition = "p",
            Id = sourceId,
        };

        return new QuarantinedChangeFeedItem
        {
            Id = QuarantinedChangeFeedItem.CreateId("orders-search", source with { Id = "a" }),
            Partition = source.Partition,
            Processor = "orders-search",
            ProcessorVersion = "1",
            Source = hasSource ? source : null!,
            Reason = "By hand.",
            FirstFailure = DateTimeOffset.UnixEpoch,
            LastFailure = DateTimeOffset.UnixEpoch,
            Quarantined = DateTimeOffset.UnixEpoch,
            Attempts = [],
            Document = document,
            DocumentTruncated = truncated ?? document is null,
            DocumentHash = hash,
        };
    }

    private static QuarantinedChangeFeedItem Record(
        string note,
        int day,
        string leaseToken,
        string processorVersion = "2026.1",
        string reason = "It can't be processed.",
        bool leaveOutDocument = false)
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
            DocumentHash = QuarantinedChangeFeedItem.ComputeDocumentHash(document),
            DeliveredDocument = document,
        };
    }
}
