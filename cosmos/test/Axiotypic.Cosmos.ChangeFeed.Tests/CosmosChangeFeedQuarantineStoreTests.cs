// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Logging.Abstractions;

namespace Axiotypic.Cosmos.ChangeFeed.Tests;

public sealed class CosmosChangeFeedQuarantineStoreTests : IDisposable
{
    private const string EmptyObjectHash = "44136fa355b3678a1146ad16f7e8649e94fb4fc21fe77e8310c060f61caaff8a";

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
            Fallback = _ => ChangeFeedItemException.CreatePermanent(message),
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

        // The store refuses to write this record, so it is written without it.
        WriteDirectly(Record("different", day: 1, leaseToken: "0", hash: candidate.DocumentHash));

        await AssertRefusesAsync(candidate);
    }

    // Storing a document removes its white space and changes how its strings are escaped.
    [Theory]
    [InlineData("""{"id":"order-1","note":"plain"}""")]
    [InlineData("""{ "id": "order-1", "note": "plain" }""")]
    [InlineData("""{"id":"order-1","note":"caf\u00e9 \/ \u0061"}""")]
    [InlineData("""{"id":"order-1","note":"café <b>"}""")]
    [InlineData("{\n\t\"id\" : \"order-1\",\n\t\"n\\u006fte\" : [ 1, { } ]\n}")]
    [InlineData("""[ "not", "an object" ]""")]
    public async Task AcceptsARetryOfARecordMadeWithoutAHash(string json)
    {
        var record = Create(JsonElement.Parse(json));
        await QuarantineAsync(record);

        var stored = Assert.Single(_gateway.Read("quarantine"));
        Assert.Equal(
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(json))),
            (string?)stored["document_sha256"]);

        await QuarantineAsync(record);

        // A later delivery has the same document and another time.
        await QuarantineAsync(Create(JsonElement.Parse(json), day: 2));

        Assert.Equal(stored.ToJsonString(), Assert.Single(_gateway.Read("quarantine")).ToJsonString());
        Assert.Null(record.DocumentHash);
    }

    [Fact]
    public async Task StoresEveryPropertyOfARecordMadeWithoutAHash()
    {
        var document = JsonElement.Parse("""{ "id": "order-1" }""");

        await QuarantineAsync(Create(document, timeToLive: 60));
        var computed = Assert.Single(_gateway.Read("quarantine"));

        using var gateway = new InMemoryCosmosGateway();
        _ = gateway.AddContainer("quarantine", "/partition");
        using var client = gateway.CreateClient();

        await new CosmosChangeFeedQuarantineStore(client.GetContainer("shop", "quarantine")).QuarantineAsync(
            Create(document, hash: QuarantinedChangeFeedItem.ComputeDocumentHash(document), timeToLive: 60),
            TestContext.Current.CancellationToken);

        Assert.Equal(Assert.Single(gateway.Read("quarantine")).ToJsonString(), computed.ToJsonString());
    }

    [Fact]
    public async Task AcceptsARetryOfARecordThatLeavesOutTheDocumentAndHasItsHash()
    {
        var document = JsonElement.Parse("""{ "id": "order-1", "note": "caf\u00e9" }""");
        var record = Create(
            document: null,
            truncated: true,
            hash: QuarantinedChangeFeedItem.ComputeDocumentHash(document));

        await QuarantineAsync(record);
        var stored = Assert.Single(_gateway.Read("quarantine")).ToJsonString();

        await QuarantineAsync(record);

        Assert.Equal(stored, Assert.Single(_gateway.Read("quarantine")).ToJsonString());
    }

    [Theory]
    [InlineData("""{"id":"order-1","note":"plain"}""")]
    [InlineData("""{ "id": "order-1", "note": "plain" }""")]
    [InlineData("""{"id":"order-1","note":"caf\u00e9"}""")]
    public async Task AcceptsARetryThatLeavesOutTheStoredDocument(string json)
    {
        var record = Create(JsonElement.Parse(json));
        await QuarantineAsync(record);
        var stored = Assert.Single(_gateway.Read("quarantine")).ToJsonString();

        await QuarantineAsync(record.WithoutDocument());

        Assert.Equal(stored, Assert.Single(_gateway.Read("quarantine")).ToJsonString());
    }

    [Fact]
    public async Task AcceptsARetryWithTheDocumentThatTheStoredRecordLeftOut()
    {
        var record = Create(JsonElement.Parse("""{ "id": "order-1", "note": "caf\u00e9" }"""));
        await QuarantineAsync(record.WithoutDocument());
        var stored = Assert.Single(_gateway.Read("quarantine"));
        Assert.False(stored.ContainsKey("document"));
        Assert.True((bool)stored["document_truncated"]!);

        await QuarantineAsync(record);

        Assert.Equal(stored.ToJsonString(), Assert.Single(_gateway.Read("quarantine")).ToJsonString());
    }

    [Fact]
    public async Task RefusesARecordWithoutItsDocumentIfTheStoredDocumentIsDifferent()
    {
        var candidate = Create(JsonElement.Parse("""{ "id": "order-1", "note": "plain" }""")).WithoutDocument();
        WriteDirectly(Create(JsonElement.Parse("""{ "note": "different" }"""), hash: candidate.DocumentHash));

        await AssertRefusesAsync(candidate);
    }

    [Theory]
    [InlineData(
        """{"id":"order-1","partition":"customer-1","_l\u0073n":7}""",
        """{"id":"order-1","partition":"customer-1","_lsn":8}""")]
    [InlineData(
        """{ "_l\u0073n": 7, "id": "order-1", "partition": "customer-1" }""",
        """{ "_l\u0073n": 8, "id": "order-1", "partition": "customer-1" }""")]
    public async Task AcceptsARetryOfADocumentWithAnEscapedSequenceNumberName(string json, string later)
    {
        var record = Create(JsonElement.Parse(json));
        await QuarantineAsync(record);
        await QuarantineAsync(record);
        await QuarantineAsync(Create(JsonElement.Parse(later)));
        _ = Assert.Single(_gateway.Read("quarantine"));

        // The processor accepts it too.
        using var gateway = new InMemoryCosmosGateway();
        _ = gateway.AddContainer("quarantine", "/partition");
        using var client = gateway.CreateClient();
        var batches = new ChangeFeedBatchProcessor(
            "orders-search",
            new ChangeFeedHostOptions { DatabaseName = "shop", SourceContainerName = "orders" },
            new CosmosChangeFeedQuarantineStore(client.GetContainer("shop", "quarantine")));
        var processor = new ScriptedItemProcessor { Fallback = _ => ChangeFeedItemException.CreatePermanent("Unknown.") };

        for (var delivery = 0; delivery < 2; delivery++)
        {
            await batches.ProcessBatchAsync(
                processor, "0", [JsonElement.Parse(delivery == 0 ? json : later)], TestContext.Current.CancellationToken);
        }

        _ = Assert.Single(gateway.Read("quarantine"));
    }

    // The SDK puts the id in a URL to read the record, which changes each of these.
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("abc ")]
    [InlineData("abc\t")]
    [InlineData("abc\n")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("a?b")]
    [InlineData("a#b")]
    [InlineData("a%20b")]
    [InlineData("a%2Fb")]
    public async Task RefusesToWriteAnIdThatCannotBeRead(string id)
    {
        await AssertDoesNotWriteAsync(Create(JsonElement.Parse("{}"), id: id), "CreateId");
    }

    [Theory]
    [InlineData("abc")]
    [InlineData(" abc")]
    [InlineData("a b.")]
    [InlineData("100%")]
    [InlineData("a%zz+&=;:,@'\"<>|^`{}[]")]
    [InlineData("café 😀")]
    public async Task AcceptsARetryOfARecordWithAnotherId(string id)
    {
        var record = Create(JsonElement.Parse("""{ "id": "order-1" }"""), id: id);

        await QuarantineAsync(record);
        await QuarantineAsync(record);

        Assert.Equal(id, (string?)Assert.Single(_gateway.Read("quarantine"))["id"]);
    }

    [Theory]
    [InlineData("""{ "id": "order-1", "note": "one" }""", """{ "id": "order-1", "note": "two" }""")]
    [InlineData("""{"id":"order-1","note":"one"}""", """{"id":"order-1","note":"two"}""")]
    public async Task RefusesADifferentDocumentInARecordMadeWithoutAHash(string first, string second)
    {
        await QuarantineAsync(Create(JsonElement.Parse(first)));
        var stored = Assert.Single(_gateway.Read("quarantine")).ToJsonString();

        await AssertRefusesAsync(Create(JsonElement.Parse(second)));
        await AssertRefusesAsync(Create(document: null, truncated: true, hash: Hash(second)));

        Assert.Equal(stored, Assert.Single(_gateway.Read("quarantine")).ToJsonString());
    }

    // A null here is a record without the property. The hash is that of the document {}.
    [Theory]
    [InlineData(null, false, null, "DocumentTruncated")]
    [InlineData(null, false, EmptyObjectHash, "DocumentTruncated")]
    [InlineData(null, true, null, "ComputeDocumentHash")]
    [InlineData(null, true, "", "ComputeDocumentHash")]
    [InlineData(null, true, "44136f", "ComputeDocumentHash")]
    [InlineData(null, true, "44136FA355B3678A1146AD16F7E8649E94FB4FC21FE77E8310C060F61CAAFF8A", "ComputeDocumentHash")]
    [InlineData("{}", true, null, "DocumentTruncated")]
    [InlineData("{}", true, EmptyObjectHash, "DocumentTruncated")]
    [InlineData("{ }", false, EmptyObjectHash, "ComputeDocumentHash")]
    [InlineData("{}", false, "44136f", "ComputeDocumentHash")]
    [InlineData("null", false, null, "null")]
    public async Task RefusesToWriteARecordThatCouldNotBeRetried(
        string? json, bool truncated, string? hash, string advice)
    {
        var document = json is null ? (JsonElement?)null : JsonElement.Parse(json);

        await AssertDoesNotWriteAsync(Create(document, truncated: truncated, hash: hash), advice);
    }

    [Fact]
    public async Task RefusesToWriteAnUndefinedDocument()
    {
        await AssertDoesNotWriteAsync(Create(default(JsonElement)), "undefined");
    }

    [Fact]
    public async Task RefusesToWriteADocumentWithHalfOfASurrogatePairUnlessItIsLeftOut()
    {
        var document = JsonElement.Parse("""{ "id": "order-1", "note": "\ud800" }""");

        _ = await Assert.ThrowsAsync<JsonException>(() => QuarantineAsync(Create(document)));
        Assert.Empty(_gateway.Read("quarantine"));

        var record = Create(
            document: null,
            truncated: true,
            hash: QuarantinedChangeFeedItem.ComputeDocumentHash(document));

        await QuarantineAsync(record);
        await QuarantineAsync(record);
        _ = Assert.Single(_gateway.Read("quarantine"));
    }

    [Fact]
    public async Task RefusesToWriteTextThatChangesWhenItIsWritten()
    {
        // Half of a surrogate pair is not text, so JSON has a replacement character in its place.
        await AssertDoesNotWriteAsync(Create(JsonElement.Parse("{}"), documentType: "\ud800"), "surrogate");
    }

    [Fact]
    public async Task RefusesToWriteARecordWithoutASource()
    {
        var record = Create(JsonElement.Parse("{}"));

        await AssertDoesNotWriteAsync(
            new QuarantinedChangeFeedItem
            {
                Id = record.Id,
                Partition = record.Partition,
                Processor = record.Processor,
                ProcessorVersion = record.ProcessorVersion,
                Source = null!,
                Reason = record.Reason,
                FirstFailure = record.FirstFailure,
                LastFailure = record.LastFailure,
                Quarantined = record.Quarantined,
                Attempts = record.Attempts,
                Document = record.Document,
            },
            "Source");
    }

    // Up to version 0.27.0, the store wrote these records.
    [Theory]
    [InlineData("""{"id":"order-1","note":"plain"}""")]
    [InlineData("""{ "id": "order-1", "note": "caf\u00e9" }""")]
    public async Task AcceptsARecordStoredWithoutAHash(string json)
    {
        var record = Create(JsonElement.Parse(json));
        WriteDirectly(record);
        var stored = Assert.Single(_gateway.Read("quarantine"));
        Assert.Null(stored["document_sha256"]);

        await QuarantineAsync(record);

        Assert.Equal(stored.ToJsonString(), Assert.Single(_gateway.Read("quarantine")).ToJsonString());
        await AssertRefusesAsync(Create(JsonElement.Parse("""{ "id": "order-1", "note": "different" }""")));
    }

    [Theory]
    [InlineData(null, true, null)]
    [InlineData(null, false, EmptyObjectHash)]
    [InlineData("{}", true, EmptyObjectHash)]
    public async Task RefusesAStoredRecordThatDoesNotShowItsDocument(string? json, bool truncated, string? hash)
    {
        WriteDirectly(Create(
            json is null ? null : JsonElement.Parse(json),
            truncated: truncated,
            hash: hash));

        await AssertRefusesAsync(Create(JsonElement.Parse("{}")));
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

    private async Task AssertDoesNotWriteAsync(QuarantinedChangeFeedItem record, string advice)
    {
        var exception = await Assert
            .ThrowsAsync<ArgumentException>(() => QuarantineAsync(record))
            .ConfigureAwait(false);

        Assert.Equal("item", exception.ParamName);
        Assert.Contains(advice, exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_gateway.Requests, request => request.StartsWith("POST", StringComparison.Ordinal));
        Assert.Empty(_gateway.Read("quarantine"));
    }

    // Writes a record that the store might refuse.
    private void WriteDirectly(QuarantinedChangeFeedItem record)
    {
        _gateway.Write(
            "quarantine",
            JsonSerializer.Serialize(record, ChangeFeedJsonContext.Shared.QuarantinedChangeFeedItem));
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
        processor ??= new ScriptedItemProcessor { Fallback = _ => ChangeFeedItemException.CreatePermanent("Unknown type.") };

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

    private static QuarantinedChangeFeedItem Record(
        string note,
        int day,
        string leaseToken,
        string processorVersion = "2026.1",
        string reason = "It can't be processed.",
        bool leaveOutDocument = false,
        string? hash = null)
    {
        var document = JsonElement.Parse(
            $$"""{"id":"order-1","partition":"customer-1","note":"{{note}}"}""");

        return Create(
            leaveOutDocument ? null : document,
            leaveOutDocument,
            hash ?? QuarantinedChangeFeedItem.ComputeDocumentHash(document),
            day,
            leaseToken,
            processorVersion,
            reason,
            delivered: document);
    }

    // Without a delivered document, this is a record that a caller outside the library can create.
    private static QuarantinedChangeFeedItem Create(
        JsonElement? document,
        bool truncated = false,
        string? hash = null,
        int day = 1,
        string leaseToken = "0",
        string processorVersion = "2026.1",
        string reason = "It can't be processed.",
        string documentType = "order.placed",
        int? timeToLive = null,
        string? id = null,
        JsonElement? delivered = null)
    {
        var at = new DateTimeOffset(2026, 8, day, 12, 0, 0, TimeSpan.Zero);

        var source = new ChangeFeedItemProvenance
        {
            DatabaseName = "shop",
            ContainerName = "orders",
            Partition = "customer-1",
            Id = "order-1",
            ETag = "\"etag-1\"",
            Timestamp = new DateTimeOffset(2026, 8, 1, 10, 0, 0, TimeSpan.Zero),
            DocumentType = documentType,
            LeaseToken = leaseToken,
        };

        return new QuarantinedChangeFeedItem
        {
            Id = id ?? QuarantinedChangeFeedItem.CreateId("orders-search", source),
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
            Document = document,
            DocumentTruncated = truncated,
            DocumentHash = hash,
            DeliveredDocument = delivered,
            TimeToLive = timeToLive,
        };
    }
}
