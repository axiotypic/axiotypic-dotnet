// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Testing;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Axiotypic.Cosmos.ChangeFeed.Tests;

public sealed class ChangeFeedBatchProcessorTests
{
    private const string ProcessorName = "orders-search";
    private const string LeaseToken = "0";

    private readonly FakeQuarantineStore _quarantine = new();
    private readonly RecordingChangeFeedMetrics _metrics = new();
    private readonly ScriptedItemProcessor _itemProcessor = new();
    private readonly ChangeFeedHostOptions _options = new()
    {
        Enabled = true,
        ProcessorName = ProcessorName,
        ProcessorVersion = "2026.1",
        DatabaseName = "shop",
        SourceContainerName = "orders",
        LeaseContainerName = "orders-leases",
        QuarantineContainerName = "orders-quarantine",
        MaxAttempts = 3,

        // Retries are immediate, so that the tests do not wait for them.
        RetryDelay = TimeSpan.Zero,
        MaxRetryDelay = TimeSpan.Zero,
    };

    [Fact]
    public async Task CountsAnItemThatTheProcessorAccepts()
    {
        await RunAsync(TestDocuments.Order("order-1"));

        _ = Assert.Single(_itemProcessor.Processed);
        Assert.Empty(_quarantine.Items);
        Assert.Equal(1, _metrics.Processed);
        Assert.Equal(1, _metrics.BatchesProcessed);
    }

    [Fact]
    public async Task GivesTheProcessorTheProvenanceOfTheItem()
    {
        await RunAsync(
            TestDocuments.Order("order-1", partition: "customer-42", timestamp: 1_700_000_000, etag: "\"abc\""));

        var provenance = Assert.Single(_itemProcessor.Processed).Provenance;

        Assert.Equal("order-1", provenance.Id);
        Assert.Equal("customer-42", provenance.Partition);
        Assert.Equal("\"abc\"", provenance.ETag);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1_700_000_000), provenance.Timestamp);
        Assert.Equal("order.placed", provenance.DocumentType);
        Assert.Equal(1, provenance.DocumentVersion);
        Assert.Equal("shop", provenance.DatabaseName);
        Assert.Equal("orders", provenance.ContainerName);
        Assert.Equal(LeaseToken, provenance.LeaseToken);
    }

    [Fact]
    public async Task QuarantinesAPermanentFailureAndContinuesWithTheBatch()
    {
        _ = _itemProcessor
            .ThenThrows(ChangeFeedItemException.Permanent("Unknown type 'order.teleported'."))
            .ThenSucceeds();

        await RunAsync(TestDocuments.Order("poison", type: "order.teleported"), TestDocuments.Order("healthy"));

        var record = Assert.Single(_quarantine.Items);
        Assert.Equal("poison", record.Source.Id);
        Assert.Equal("order.teleported", record.Source.DocumentType);
        Assert.Equal("Unknown type 'order.teleported'.", record.Reason);
        Assert.Equal("2026.1", record.ProcessorVersion);
        Assert.Equal(ProcessorName, record.Processor);

        Assert.Equal("healthy", Assert.Single(_itemProcessor.Processed).Provenance.Id);
        Assert.Equal([ChangeFeedQuarantineReason.Permanent], _metrics.QuarantineReasons);
        Assert.Equal(1, _metrics.BatchesProcessed);
    }

    [Theory]
    [InlineData(1023, false)]
    [InlineData(1022, true)]
    public async Task KeepsSurrogatePairsWholeWhenItShortensAMessage(int prefixLength, bool keepsCharacter)
    {
        var prefix = new string('a', prefixLength);
        var expected = prefix + (keepsCharacter ? "😀" : string.Empty);
        _ = _itemProcessor.ThenThrows(ChangeFeedItemException.Permanent(prefix + "😀tail"));

        await RunAsync(TestDocuments.Order("poison"));

        var record = Assert.Single(_quarantine.Items);
        Assert.Equal(expected, record.Reason);
        Assert.Equal(expected, Assert.Single(record.Attempts).Error);

        var json = JsonSerializer.SerializeToElement(record);
        Assert.Equal(expected, json.GetProperty("reason").GetString());
        Assert.Equal(expected, json.GetProperty("attempts")[0].GetProperty("error").GetString());
    }

    [Fact]
    public async Task RecordsTheDocumentVersionThatWasRefused()
    {
        _ = _itemProcessor.ThenThrows(ChangeFeedItemException.Permanent("Unsupported version 7."));

        await RunAsync(TestDocuments.Order("order-1", version: 7));

        Assert.Equal(7, Assert.Single(_quarantine.Items).Source.DocumentVersion);
    }

    [Fact]
    public async Task QuarantinesADocumentWithNoIdWithoutProcessingIt()
    {
        await RunAsync(JsonElement.Parse("""{ "partition": "p", "_t": "order.placed" }"""));

        Assert.Equal(0, _itemProcessor.Attempts);

        var record = Assert.Single(_quarantine.Items);
        Assert.Equal("The document has no usable 'id' property.", record.Reason);
        Assert.StartsWith("_malformed-", record.Source.Id, StringComparison.Ordinal);
        Assert.Equal(ChangeFeedItemProvenance.UnknownPartition, record.Partition);
        Assert.Empty(record.Attempts);
        Assert.Equal(record.Quarantined, record.FirstFailure);
        Assert.Equal([ChangeFeedQuarantineReason.Malformed], _metrics.QuarantineReasons);
    }

    [Theory]
    [InlineData("""{ "id": "order-1", "partition": "p", "_t": "\uD800" }""", "No usable _t.")]
    [InlineData("""{ "id": "order-1", "partition": "p", "_t": "t", "_ts": 253402300800 }""", "No usable _ts.")]
    public async Task ProcessesADocumentWithUnusableOptionalProperties(string json, string expectedReason)
    {
        _itemProcessor.Fallback = item => item.Provenance switch
        {
            { DocumentType: null } => ChangeFeedItemException.Permanent("No usable _t."),
            { Timestamp: null } => ChangeFeedItemException.Permanent("No usable _ts."),
            _ => null,
        };

        await RunAsync(JsonElement.Parse(json));

        Assert.Equal(1, _itemProcessor.Attempts);

        var record = Assert.Single(_quarantine.Items);
        Assert.Equal("order-1", record.Source.Id);
        Assert.Equal(expectedReason, record.Reason);
        Assert.Equal([ChangeFeedQuarantineReason.Permanent], _metrics.QuarantineReasons);
    }

    [Fact]
    public async Task KeepsTheHashOfADocumentThatCannotBeWritten()
    {
        var malformed = JsonElement.Parse("""{ "id": "\uD800" }""");
        var missing = default(JsonElement);
        var empty = JsonElement.Parse("null");

        await RunAsync(malformed, missing, empty, TestDocuments.Order("healthy"));

        Assert.Equal("healthy", Assert.Single(_itemProcessor.Processed).Provenance.Id);
        Assert.Equal(
            [
                ChangeFeedQuarantineReason.Malformed,
                ChangeFeedQuarantineReason.Malformed,
                ChangeFeedQuarantineReason.Malformed,
            ],
            _metrics.QuarantineReasons);
        Assert.Equal(
            new[] { malformed, missing, empty }.Select(QuarantinedChangeFeedItem.ComputeDocumentHash),
            _quarantine.Items.Select(record => record.DocumentHash));
        Assert.All(_quarantine.Items, record =>
        {
            Assert.True(record.DocumentTruncated);
            Assert.False(JsonSerializer.SerializeToElement(record).TryGetProperty("document", out _));
        });
    }

    [Fact]
    public async Task ContinuesAfterADocumentWithAPropertyNameThatCannotBeDecoded()
    {
        _itemProcessor.Fallback = item =>
        {
            try
            {
                _ = item.Deserialize<Dictionary<string, JsonElement>>(JsonSerializerOptions.Default);
                return null;
            }
            catch (ChangeFeedItemException exception)
            {
                return exception;
            }
        };

        await RunAsync(
            JsonElement.Parse("""{ "id": "poison", "partition": "customer-1", "\uD800": 1 }"""),
            TestDocuments.Order("healthy"));

        Assert.Equal("healthy", Assert.Single(_itemProcessor.Processed).Provenance.Id);

        var record = Assert.Single(_quarantine.Items);
        Assert.Equal("poison", record.Source.Id);
        Assert.Equal("customer-1", record.Partition);
        Assert.True(record.DocumentTruncated);
        Assert.Equal([ChangeFeedQuarantineReason.Permanent], _metrics.QuarantineReasons);
    }

    [Fact]
    public async Task RetriesAConverterThatFailsOnce()
    {
        var options = new JsonSerializerOptions { Converters = { new FailsOnce() } };
        _itemProcessor.Fallback = item =>
        {
            try
            {
                _ = item.Deserialize<Uri>(options);
                return null;
            }
            catch (TimeoutException exception)
            {
                return exception;
            }
        };

        await RunAsync(TestDocuments.Order("order-1"));

        Assert.Equal("order-1", Assert.Single(_itemProcessor.Processed).Provenance.Id);
        Assert.Equal(1, _metrics.Retries);
        Assert.Empty(_quarantine.Items);
    }

    [Fact]
    public async Task KeepsADocumentWithAnEscapedSurrogatePair()
    {
        await RunAsync(JsonElement.Parse("""{ "note": "\uD83D\uDE00" }"""));

        var record = Assert.Single(_quarantine.Items);
        Assert.False(record.DocumentTruncated);
        Assert.Equal(
            "😀",
            JsonSerializer.SerializeToElement(record).GetProperty("document").GetProperty("note").GetString());
    }

    [Fact]
    public async Task GivesDifferentMalformedDocumentsDifferentRecords()
    {
        await RunAsync(
            JsonElement.Parse("""{ "partition": "a" }"""),
            JsonElement.Parse("""{ "partition": "b" }"""));

        Assert.Equal(2, _quarantine.Items.Select(record => record.Id).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public async Task GivesAMalformedDocumentTheSameRecordWhenItIsDeliveredAgain()
    {
        var document = JsonElement.Parse("""{ "partition": "a", "note": "no id here" }""");

        await RunAsync(document);
        await RunAsync(document);

        Assert.Equal(2, _quarantine.Items.Count);
        _ = Assert.Single(_quarantine.Items.Select(record => record.Id).Distinct(StringComparer.Ordinal));
    }

    [Fact]
    public async Task RetriesATransientFailure()
    {
        _ = _itemProcessor
            .ThenThrows(new TimeoutException("The database is busy."))
            .ThenThrows(new TimeoutException("The database is busy."))
            .ThenSucceeds();

        await RunAsync(TestDocuments.Order("order-1"));

        _ = Assert.Single(_itemProcessor.Processed);
        Assert.Equal(3, _itemProcessor.Attempts);
        Assert.Equal(2, _metrics.Retries);
        Assert.Empty(_quarantine.Items);
        Assert.Equal(0, _metrics.BatchesFailed);
    }

    [Fact]
    public async Task RetriesAMixedAggregateInEitherOrder()
    {
        var permanent = ChangeFeedItemException.Permanent("Invalid order.");
        var timeout = new TimeoutException();
        _ = _itemProcessor
            .ThenThrows(new AggregateException(permanent, timeout))
            .ThenThrows(new AggregateException(timeout, permanent))
            .ThenSucceeds();

        await RunAsync(TestDocuments.Order("order-1"));

        Assert.Equal("order-1", Assert.Single(_itemProcessor.Processed).Provenance.Id);
        Assert.Equal(2, _metrics.Retries);
        Assert.Empty(_quarantine.Items);
    }

    [Fact]
    public async Task QuarantinesAnAggregateOfPermanentFailuresWithoutRetrying()
    {
        _ = _itemProcessor.ThenThrows(new AggregateException(
            ChangeFeedItemException.Permanent("Unknown type."),
            ChangeFeedItemException.Permanent("Unsupported version.")));

        await RunAsync(TestDocuments.Order("order-1"));

        var record = Assert.Single(_quarantine.Items);
        Assert.Equal(ChangeFeedItemFailureKind.Permanent, Assert.Single(record.Attempts).Kind);
        Assert.Equal(0, _metrics.Retries);
    }

    [Fact]
    public async Task FailsTheBatchWhenATransientFailureOutlastsTheRetries()
    {
        _itemProcessor.Fallback = _ => new TimeoutException("The database is down.");

        var exception = await Assert.ThrowsAsync<ChangeFeedBatchFailedException>(
            () => RunAsync(TestDocuments.Order("order-1")));

        _ = Assert.IsType<TimeoutException>(exception.InnerException);
        Assert.Equal(_options.MaxAttempts, _itemProcessor.Attempts);
        Assert.Empty(_quarantine.Items);
        Assert.Equal(1, _metrics.BatchesFailed);
        Assert.Equal(0, _metrics.BatchesProcessed);
    }

    [Fact]
    public async Task TreatsAnUnrecognizedExceptionAsTransient()
    {
        _itemProcessor.Fallback = _ => new InvalidOperationException("Nobody planned for this.");

        _ = await Assert.ThrowsAsync<ChangeFeedBatchFailedException>(
            () => RunAsync(TestDocuments.Order("order-1")));

        Assert.Empty(_quarantine.Items);
    }

    [Fact]
    public async Task FailsTheBatchWhenTheRecordCannotBeStored()
    {
        _quarantine.Throws = new InvalidOperationException("The quarantine container is unreachable.");
        _ = _itemProcessor.ThenThrows(ChangeFeedItemException.Permanent("Unknown type."));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => RunAsync(TestDocuments.Order("order-1")));

        Assert.Same(_quarantine.Throws, exception);
        Assert.Empty(_metrics.QuarantineReasons);
        Assert.Equal(0, _metrics.BatchesProcessed);
        Assert.Equal(1, _metrics.BatchesFailed);
    }

    [Fact]
    public async Task WaitsBeforeEachRetry()
    {
        _options.RetryDelay = TimeSpan.FromHours(1);
        _options.MaxRetryDelay = TimeSpan.FromHours(1);
        _ = _itemProcessor.ThenThrows(new TimeoutException()).ThenThrows(new TimeoutException());
        var time = new ImpatientTimeProvider();

        await CreateBatchProcessor(timeProvider: time).ProcessBatchAsync(
            _itemProcessor, LeaseToken, [TestDocuments.Order("order-1")], TestContext.Current.CancellationToken);

        // Each delay is random, but the chance that one is zero is less than 1 in 3 million.
        Assert.Equal(2, time.Delays.Count);
        Assert.All(time.Delays, delay => Assert.InRange(delay, TimeSpan.FromMilliseconds(1), _options.MaxRetryDelay));
    }

    [Fact]
    public async Task RecordsEveryAttemptWithTheFirstAndLastFailure()
    {
        _ = _itemProcessor
            .ThenThrows(new TimeoutException("Busy."))
            .ThenThrows(new TimeoutException("Busy."))
            .ThenThrows(ChangeFeedItemException.Permanent("The payload cannot be mapped."));

        await RunAsync(TestDocuments.Order("order-1"));

        var record = Assert.Single(_quarantine.Items);

        Assert.Equal([1, 2, 3], record.Attempts.Select(attempt => attempt.Attempt));
        Assert.Equal(
            [
                ChangeFeedItemFailureKind.Transient,
                ChangeFeedItemFailureKind.Transient,
                ChangeFeedItemFailureKind.Permanent,
            ],
            record.Attempts.Select(attempt => attempt.Kind));
        Assert.Equal(record.Attempts[0].At, record.FirstFailure);
        Assert.Equal(record.Attempts[^1].At, record.LastFailure);
    }

    [Fact]
    public async Task KeepsTheSourceDocument()
    {
        _ = _itemProcessor.ThenThrows(ChangeFeedItemException.Permanent("Unknown type."));

        await RunAsync(TestDocuments.Order("order-1", partition: "customer-9"));

        var record = Assert.Single(_quarantine.Items);

        Assert.False(record.DocumentTruncated);
        Assert.Equal("customer-9", record.Document!.Value.GetProperty("partition").GetString());
    }

    [Fact]
    public async Task LeavesOutADocumentLargerThanTheLimit()
    {
        _options.MaxQuarantinedDocumentBytes = 16;
        _ = _itemProcessor.ThenThrows(ChangeFeedItemException.Permanent("Unknown type."));

        await RunAsync(TestDocuments.Order("order-1"));

        var record = Assert.Single(_quarantine.Items);

        Assert.True(record.DocumentTruncated);
        Assert.Null(record.Document);
        Assert.NotNull(record.DocumentHash);
        Assert.Equal("order-1", record.Source.Id);
    }

    // Cosmos accepts an item of up to 2 MB, and adds properties of its own to it.
    [Theory]
    [InlineData(1_990_000, true)]
    [InlineData(2_000_000, false)]
    public async Task LeavesOutADocumentThatWouldMakeTheRecordTooLarge(int length, bool kept)
    {
        _options.MaxQuarantinedDocumentBytes = int.MaxValue;
        _ = _itemProcessor.ThenThrows(ChangeFeedItemException.Permanent("Unknown type."));

        await RunAsync(JsonElement.Parse($$"""{ "id": "large", "partition": "p", "note": "{{new string('n', length)}}" }"""));

        var record = Assert.Single(_quarantine.Items);
        Assert.Equal(kept, record.Document.HasValue);
        Assert.Equal(!kept, record.DocumentTruncated);
    }

    [Theory]
    [InlineData(127, "object", true)]
    [InlineData(127, "array", true)]
    [InlineData(128, "object", false)]
    [InlineData(128, "array", false)]
    public async Task LeavesOutADocumentTooDeepToFitInARecord(int levels, string kind, bool kept)
    {
        _ = _itemProcessor.ThenThrows(ChangeFeedItemException.Permanent("Unknown type."));
        var document = TestDocuments.Nested("deep", levels, arrays: kind is "array");

        await RunAsync(document);

        var record = Assert.Single(_quarantine.Items);
        Assert.Equal(kept, record.Document.HasValue);
        Assert.Equal(!kept, record.DocumentTruncated);
        Assert.Equal(QuarantinedChangeFeedItem.ComputeDocumentHash(document), record.DocumentHash);
    }

    [Fact]
    public async Task KeepsTheRecordForeverUnlessATimeToLiveIsSet()
    {
        _ = _itemProcessor.ThenThrows(ChangeFeedItemException.Permanent("Unknown type."));

        await RunAsync(TestDocuments.Order("order-1"));

        var record = Assert.Single(_quarantine.Items);

        // The container's default would apply to a record without a ttl.
        Assert.Equal(-1, record.TimeToLive);
        Assert.Equal(-1, JsonSerializer.SerializeToElement(record).GetProperty("ttl").GetInt32());
    }

    [Fact]
    public async Task RoundsTheTimeToLiveUpToWholeSeconds()
    {
        _options.QuarantineTimeToLive = TimeSpan.FromDays(30) + TimeSpan.FromMilliseconds(1);
        _ = _itemProcessor.ThenThrows(ChangeFeedItemException.Permanent("Unknown type."));

        await RunAsync(TestDocuments.Order("order-1"));

        var record = Assert.Single(_quarantine.Items);

        Assert.Equal(2_592_001, record.TimeToLive);
        Assert.Equal(2_592_001, JsonSerializer.SerializeToElement(record).GetProperty("ttl").GetInt32());
    }

    [Fact]
    public async Task AbandonsTheBatchWhenTheHostShutsDown()
    {
        using var cancellation = new CancellationTokenSource();

        _itemProcessor.Fallback = _ =>
        {
            cancellation.Cancel();
            return new OperationCanceledException(cancellation.Token);
        };

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CreateBatchProcessor().ProcessBatchAsync(
                _itemProcessor, LeaseToken, [TestDocuments.Order("order-1")], cancellation.Token));

        Assert.Empty(_quarantine.Items);
        Assert.Equal(0, _metrics.BatchesProcessed);
        Assert.Equal(0, _metrics.BatchesFailed);
    }

    // Some clients, such as the one for SQL Server, report cancellation as an exception of their own.
    [Fact]
    public async Task AbandonsTheBatchWhenAClientReportsCancellationAsAnotherException()
    {
        using var cancellation = new CancellationTokenSource();

        _itemProcessor.Fallback = _ =>
        {
            cancellation.Cancel();
            return new IOException("Operation cancelled by user.");
        };

        var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CreateBatchProcessor().ProcessBatchAsync(
                _itemProcessor, LeaseToken, [TestDocuments.Order("order-1")], cancellation.Token));

        Assert.Equal(cancellation.Token, exception.CancellationToken);
        Assert.Equal(1, _itemProcessor.Attempts);
        Assert.Equal(0, _metrics.Retries);
        Assert.Equal(0, _metrics.BatchesFailed);
    }

    // It can have stopped before the item was finished.
    [Fact]
    public async Task AbandonsTheBatchWhenTheItemProcessorReturnsAfterCancellation()
    {
        using var cancellation = new CancellationTokenSource();

        _itemProcessor.Fallback = _ =>
        {
            cancellation.Cancel();
            return null;
        };

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CreateBatchProcessor().ProcessBatchAsync(
                _itemProcessor, LeaseToken, [TestDocuments.Order("order-1")], cancellation.Token));

        Assert.Equal(0, _metrics.Processed);
        Assert.Equal(0, _metrics.BatchesProcessed);
        Assert.Equal(0, _metrics.BatchesFailed);
    }

    [Theory]
    [InlineData("""{ "id": "order-1", "partition": "customer-1" }""")]
    [InlineData("""{ "partition": "customer-1" }""")]
    public async Task AbandonsTheBatchWhenTheQuarantineStoreReturnsAfterCancellation(string json)
    {
        using var cancellation = new CancellationTokenSource();
        _ = _itemProcessor.ThenThrows(ChangeFeedItemException.Permanent("Unknown type."));
        _quarantine.Storing = cancellation.Cancel;

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CreateBatchProcessor().ProcessBatchAsync(
                _itemProcessor, LeaseToken, [JsonElement.Parse(json)], cancellation.Token));

        Assert.Equal(0, _metrics.BatchesProcessed);
        Assert.Equal(0, _metrics.BatchesFailed);
    }

    [Fact]
    public async Task DoesNotQuarantineAnItemAfterCancellation()
    {
        using var cancellation = new CancellationTokenSource();

        _itemProcessor.Fallback = _ =>
        {
            cancellation.Cancel();
            return ChangeFeedItemException.Permanent("The response is empty.");
        };

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CreateBatchProcessor().ProcessBatchAsync(
                _itemProcessor, LeaseToken, [TestDocuments.Order("order-1")], cancellation.Token));

        Assert.Empty(_quarantine.Items);
        Assert.Equal(0, _metrics.BatchesFailed);
    }

    [Fact]
    public async Task DoesNotCountABatchAsFailedWhenCancellationStopsTheQuarantineStore()
    {
        using var cancellation = new CancellationTokenSource();
        _ = _itemProcessor.ThenThrows(ChangeFeedItemException.Permanent("Unknown type."));
        _quarantine.Throws = new IOException("Operation cancelled by user.");
        _quarantine.Storing = cancellation.Cancel;

        _ = await Assert.ThrowsAsync<IOException>(
            () => CreateBatchProcessor().ProcessBatchAsync(
                _itemProcessor, LeaseToken, [TestDocuments.Order("order-1")], cancellation.Token));

        Assert.Equal(0, _metrics.BatchesFailed);
    }

    [Fact]
    public async Task ReportsWhenEachProcessedItemWasWritten()
    {
        await RunAsync(
            TestDocuments.Order("order-1", timestamp: 1_700_000_000),
            TestDocuments.Order("order-2", timestamp: 1_700_000_060));

        Assert.Equal(
            [DateTimeOffset.FromUnixTimeSeconds(1_700_000_000), DateTimeOffset.FromUnixTimeSeconds(1_700_000_060)],
            _metrics.ProcessedTimestamps);
    }

    [Fact]
    public async Task ProcessesItemsInTheOrderTheyWereDelivered()
    {
        await RunAsync(
            TestDocuments.Order("later", partition: "a", timestamp: 1_700_000_060),
            TestDocuments.Order("earlier", partition: "b", timestamp: 1_700_000_000));

        Assert.Equal(["later", "earlier"], _itemProcessor.Processed.Select(item => item.Provenance.Id));
    }

    [Fact]
    public async Task PrefersTheProcessorsOwnClassificationToTheClassifiers()
    {
        _ = _itemProcessor
            .ThenThrows(ChangeFeedItemException.Transient("Busy."))
            .ThenSucceeds()
            .ThenThrows(ChangeFeedItemException.Permanent("Unknown type."));

        var classifier = new Contrary();
        await CreateBatchProcessor(classifier).ProcessBatchAsync(
            _itemProcessor,
            LeaseToken,
            [TestDocuments.Order("order-1"), TestDocuments.Order("order-2")],
            TestContext.Current.CancellationToken);

        Assert.Equal("order-1", Assert.Single(_itemProcessor.Processed).Provenance.Id);
        Assert.Equal("order-2", Assert.Single(_quarantine.Items).Source.Id);
        Assert.Equal(0, classifier.Calls);
    }

    [Fact]
    public async Task KeepsTheOutcomeOfAnItemWhenMetricsCannotBeRecorded()
    {
        _ = _itemProcessor
            .ThenSucceeds()
            .ThenThrows(new TimeoutException())
            .ThenSucceeds()
            .ThenThrows(ChangeFeedItemException.Permanent("Unknown type."));

        await CreateBatchProcessor(metrics: new FailingMetrics()).ProcessBatchAsync(
            _itemProcessor,
            LeaseToken,
            [
                TestDocuments.Order("processed", timestamp: 1_700_000_000),
                TestDocuments.Order("retried"),
                TestDocuments.Order("quarantined"),
                JsonElement.Parse("""{ "partition": "p" }"""),
            ],
            TestContext.Current.CancellationToken);

        Assert.Equal(["processed", "retried"], _itemProcessor.Processed.Select(item => item.Provenance.Id));
        Assert.Collection(
            _quarantine.Items,
            record => Assert.Equal("quarantined", record.Source.Id),
            record => Assert.StartsWith("_malformed-", record.Source.Id, StringComparison.Ordinal));
        Assert.Equal(4, _itemProcessor.Attempts);
    }

    [Fact]
    public async Task KeepsTheFailureOfABatchWhenMetricsCannotBeRecorded()
    {
        _itemProcessor.Fallback = _ => new TimeoutException();

        _ = await Assert.ThrowsAsync<ChangeFeedBatchFailedException>(() =>
            CreateBatchProcessor(metrics: new FailingMetrics()).ProcessBatchAsync(
                _itemProcessor,
                LeaseToken,
                [TestDocuments.Order("order-1")],
                TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(1024, 1024)]
    [InlineData(1025, 1024)]
    public async Task ShortensALongDocumentTypeInTheRecordOnly(int length, int expected)
    {
        _ = _itemProcessor.ThenSucceeds().ThenThrows(ChangeFeedItemException.Permanent("Unknown type."));
        var type = new string('t', length);

        await RunAsync(
            TestDocuments.Order("order-1", type: type),
            TestDocuments.Order("order-2", partition: "customer-2", type: type, etag: "\"abc\"", timestamp: 1));

        Assert.Equal(type, Assert.Single(_itemProcessor.Processed).Provenance.DocumentType);

        var source = Assert.Single(_quarantine.Items).Source;
        Assert.Equal(type[..expected], source.DocumentType);
        Assert.Equal("order-2", source.Id);
        Assert.Equal("customer-2", source.Partition);
        Assert.Equal("\"abc\"", source.ETag);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1), source.Timestamp);
        Assert.Equal(1, source.DocumentVersion);
        Assert.Equal(LeaseToken, source.LeaseToken);
        Assert.Equal("shop", source.DatabaseName);
        Assert.Equal("orders", source.ContainerName);
    }

    [Fact]
    public async Task UsesTheClassifierItIsGiven()
    {
        _itemProcessor.Fallback = _ => new NotSupportedException("This document cannot be mapped.");

        await CreateBatchProcessor(new NotSupportedIsPermanent()).ProcessBatchAsync(
            _itemProcessor, LeaseToken, [TestDocuments.Order("order-1")], TestContext.Current.CancellationToken);

        _ = Assert.Single(_quarantine.Items);
        Assert.Equal(1, _itemProcessor.Attempts);
    }

    // The same limits as a host has. The times are in ticks.
    [Theory]
    [InlineData(nameof(ChangeFeedHostOptions.MaxAttempts), 0, false)]
    [InlineData(nameof(ChangeFeedHostOptions.MaxAttempts), -1, false)]
    [InlineData(nameof(ChangeFeedHostOptions.MaxAttempts), 1, true)]
    [InlineData(nameof(ChangeFeedHostOptions.MaxAttempts), 100, true)]
    [InlineData(nameof(ChangeFeedHostOptions.MaxAttempts), 101, false)]
    [InlineData(nameof(ChangeFeedHostOptions.RetryDelay), -1, false)]
    [InlineData(nameof(ChangeFeedHostOptions.RetryDelay), 0, true)]
    [InlineData(nameof(ChangeFeedHostOptions.MaxRetryDelay), -1, false)]
    [InlineData(nameof(ChangeFeedHostOptions.MaxRetryDelay), 0, true)]
    [InlineData(nameof(ChangeFeedHostOptions.MaxRetryDelay), long.MaxValue, true)]
    [InlineData(nameof(ChangeFeedHostOptions.MaxQuarantinedDocumentBytes), -1, false)]
    [InlineData(nameof(ChangeFeedHostOptions.MaxQuarantinedDocumentBytes), 0, true)]
    [InlineData(nameof(ChangeFeedHostOptions.MaxQuarantinedDocumentBytes), int.MaxValue, true)]
    [InlineData(nameof(ChangeFeedHostOptions.QuarantineTimeToLive), -1, false)]
    [InlineData(nameof(ChangeFeedHostOptions.QuarantineTimeToLive), 0, false)]
    [InlineData(nameof(ChangeFeedHostOptions.QuarantineTimeToLive), 1, true)]
    [InlineData(nameof(ChangeFeedHostOptions.QuarantineTimeToLive), int.MaxValue * TimeSpan.TicksPerSecond, true)]
    [InlineData(nameof(ChangeFeedHostOptions.QuarantineTimeToLive), (int.MaxValue * TimeSpan.TicksPerSecond) + 1, false)]
    [InlineData(nameof(ChangeFeedHostOptions.QuarantineTimeToLive), (int.MaxValue + 1L) * TimeSpan.TicksPerSecond, false)]
    public async Task ChecksTheBatchSettingsAsAHostDoes(string setting, long value, bool isValid)
    {
        var property = typeof(ChangeFeedHostOptions).GetProperty(setting)!;
        var original = property.GetValue(_options);
        object changedValue = property.PropertyType == typeof(int) ? (int)value : TimeSpan.FromTicks(value);
        property.SetValue(_options, changedValue);
        using var services = new ServiceCollection().BuildServiceProvider();
        var hosted = new ChangeFeedHostOptionsValidation(services).Validate(ProcessorName, _options);

        if (isValid)
        {
            Assert.True(hosted.Succeeded);
            await RunAsync(TestDocuments.Order("order-1"));
            Assert.Equal(1, _itemProcessor.Attempts);
            return;
        }

        var exception = Assert.Throws<ArgumentException>("options", () => CreateBatchProcessor());
        var failure = Assert.Single(hosted.Failures!);
        Assert.Contains(setting, failure, StringComparison.Ordinal);
        Assert.Contains(failure, exception.Message, StringComparison.Ordinal);

        // Options can also change after the constructor has checked them.
        property.SetValue(_options, original);
        var processor = CreateBatchProcessor();
        property.SetValue(_options, changedValue);
        _itemProcessor.Fallback = _ => ChangeFeedItemException.Permanent("Unknown type.");

        var changed = await Assert.ThrowsAsync<InvalidOperationException>(() => processor.ProcessBatchAsync(
            _itemProcessor, LeaseToken, [TestDocuments.Order("order-1")], TestContext.Current.CancellationToken));

        Assert.Contains(failure, changed.Message, StringComparison.Ordinal);
        Assert.Equal(0, _itemProcessor.Attempts);
        Assert.Empty(_quarantine.Items);
        Assert.Equal(1, _metrics.BatchesFailed);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(TimeSpan.TicksPerSecond, 1)]
    [InlineData(TimeSpan.TicksPerSecond + 1, 2)]
    [InlineData((2_147_483_646 * TimeSpan.TicksPerSecond) + 1, int.MaxValue)]
    [InlineData(int.MaxValue * TimeSpan.TicksPerSecond, int.MaxValue)]
    public async Task RoundsTheTimeToLiveUpToAWholeSecond(long ticks, int expected)
    {
        _options.QuarantineTimeToLive = TimeSpan.FromTicks(ticks);
        _ = _itemProcessor.ThenThrows(ChangeFeedItemException.Permanent("Unknown type."));

        await RunAsync(TestDocuments.Order("order-1"));

        Assert.Equal(expected, Assert.Single(_quarantine.Items).TimeToLive);
    }

    [Fact]
    public void ReportsEveryInvalidBatchSetting()
    {
        _options.MaxAttempts = 0;
        _options.MaxQuarantinedDocumentBytes = -1;

        var exception = Assert.Throws<ArgumentException>("options", () => CreateBatchProcessor());

        Assert.Contains(nameof(ChangeFeedHostOptions.MaxAttempts), exception.Message, StringComparison.Ordinal);
        Assert.Contains(
            nameof(ChangeFeedHostOptions.MaxQuarantinedDocumentBytes), exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ABatchReportsEverySettingThatBecameInvalid()
    {
        var processor = CreateBatchProcessor();
        _options.MaxAttempts = 0;
        _options.MaxQuarantinedDocumentBytes = -1;

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => processor.ProcessBatchAsync(
            _itemProcessor, LeaseToken, [], TestContext.Current.CancellationToken));

        Assert.Contains(nameof(ChangeFeedHostOptions.MaxAttempts), exception.Message, StringComparison.Ordinal);
        Assert.Contains(
            nameof(ChangeFeedHostOptions.MaxQuarantinedDocumentBytes), exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACanceledBatchIsNotAFailureWhateverItsSettings()
    {
        var processor = CreateBatchProcessor();
        _options.MaxAttempts = 0;

        _ = await Assert.ThrowsAsync<OperationCanceledException>(() => processor.ProcessBatchAsync(
            _itemProcessor, LeaseToken, [TestDocuments.Order("order-1")], new CancellationToken(canceled: true)));

        Assert.Equal(0, _metrics.BatchesFailed);
    }

    [Fact]
    public async Task NeedsNoHostSettings()
    {
        var processor = new ChangeFeedBatchProcessor(
            ProcessorName,
            new ChangeFeedHostOptions(),
            _quarantine,
            ChangeFeedFailureClassifier.Default,
            _metrics,
            TimeProvider.System,
            NullLogger.Instance);

        await processor.ProcessBatchAsync(
            _itemProcessor, LeaseToken, [TestDocuments.Order("order-1")], TestContext.Current.CancellationToken);

        _ = Assert.Single(_itemProcessor.Processed);
    }

    // The example in the README shows the same three outcomes.
    [Fact]
    public async Task RunsWithoutAClassifierMetricsAClockOrALogger()
    {
        var batch = new ChangeFeedBatchProcessor(ProcessorName, _options, _quarantine);
        _itemProcessor.Fallback = item => item.Provenance.Id switch
        {
            "permanent" => ChangeFeedItemException.Permanent("The order has no total."),
            "transient" => new TimeoutException("The service is busy."),
            _ => null,
        };

        var before = DateTimeOffset.UtcNow;
        await batch.ProcessBatchAsync(
            _itemProcessor,
            LeaseToken,
            [TestDocuments.Order("order-1"), TestDocuments.Order("permanent")],
            TestContext.Current.CancellationToken);
        var after = DateTimeOffset.UtcNow;

        Assert.Equal("order-1", Assert.Single(_itemProcessor.Processed).Provenance.Id);
        Assert.Equal(2, _itemProcessor.Attempts);

        var record = Assert.Single(_quarantine.Items);
        Assert.Equal("permanent", record.Source.Id);
        Assert.Equal("The order has no total.", record.Reason);
        Assert.InRange(record.Quarantined, before, after);

        var exception = await Assert.ThrowsAsync<ChangeFeedBatchFailedException>(() => batch.ProcessBatchAsync(
            _itemProcessor, LeaseToken, [TestDocuments.Order("transient")], TestContext.Current.CancellationToken));

        _ = Assert.IsType<TimeoutException>(exception.InnerException);
        Assert.Equal(2 + _options.MaxAttempts, _itemProcessor.Attempts);
        _ = Assert.Single(_quarantine.Items);
    }

    [Theory]
    [InlineData("succeeds")]
    [InlineData("recovers")]
    [InlineData("permanent")]
    [InlineData("bad request")]
    [InlineData("transient")]
    [InlineData("malformed")]
    [InlineData("canceled before")]
    [InlineData("canceled during")]
    public async Task BothConstructorsGiveTheSameOutcome(string scenario)
    {
        var shorter = await RunScenarioAsync(
            store => new ChangeFeedBatchProcessor(ProcessorName, _options, store), scenario);
        var full = await RunScenarioAsync(
            store => new ChangeFeedBatchProcessor(
                ProcessorName,
                _options,
                store,
                ChangeFeedFailureClassifier.Default,
                _metrics,
                TimeProvider.System,
                NullLogger.Instance),
            scenario);

        Assert.Equal(full, shorter);

        // The attempts, the processed items, the quarantined items and the exception, worked out by hand.
        var expected = scenario switch
        {
            "succeeds" => new Outcome(2, 2, 0, null),
            "recovers" => new Outcome(3, 2, 0, null),
            "permanent" or "bad request" => new Outcome(2, 1, 1, null),
            "transient" => new Outcome(3, 0, 0, typeof(ChangeFeedBatchFailedException)),
            "malformed" => new Outcome(1, 1, 1, null),
            "canceled before" => new Outcome(0, 0, 0, typeof(OperationCanceledException)),
            _ => new Outcome(1, 1, 0, typeof(OperationCanceledException)),
        };
        Assert.Equal(expected, shorter);
    }

    [Fact]
    public void BothConstructorsCheckTheirArguments()
    {
        _ = Assert.Throws<ArgumentNullException>(
            "processorName", () => new ChangeFeedBatchProcessor(null!, _options, _quarantine));
        _ = Assert.Throws<ArgumentException>(
            "processorName", () => new ChangeFeedBatchProcessor(" ", _options, _quarantine));
        _ = Assert.Throws<ArgumentNullException>(
            "options", () => new ChangeFeedBatchProcessor(ProcessorName, null!, _quarantine));
        _ = Assert.Throws<ArgumentNullException>(
            "quarantineStore", () => new ChangeFeedBatchProcessor(ProcessorName, _options, null!));

        _options.MaxAttempts = 0;
        _options.MaxQuarantinedDocumentBytes = -1;

        var full = Assert.Throws<ArgumentException>("options", () => CreateBatchProcessor());
        var shorter = Assert.Throws<ArgumentException>(
            "options", () => new ChangeFeedBatchProcessor(ProcessorName, _options, _quarantine));

        Assert.Equal(full.Message, shorter.Message);
    }

    // A factory is given no services when it chooses a constructor, and both of them fit these arguments.
    [Fact]
    public async Task AFactoryUsesTheRegisteredServices()
    {
        using var services = new ServiceCollection()
            .AddSingleton<IChangeFeedFailureClassifier, NotSupportedIsPermanent>()
            .AddSingleton<IChangeFeedMetrics>(_metrics)
            .AddSingleton(TimeProvider.System)
            .AddSingleton<ILogger>(NullLogger.Instance)
            .BuildServiceProvider();
        var create = ActivatorUtilities.CreateFactory<ChangeFeedBatchProcessor>(
            [typeof(string), typeof(ChangeFeedHostOptions), typeof(IChangeFeedQuarantineStore)]);
        _itemProcessor.Fallback = _ => new NotSupportedException("This document cannot be mapped.");

        await create(services, [ProcessorName, _options, _quarantine]).ProcessBatchAsync(
            _itemProcessor, LeaseToken, [TestDocuments.Order("order-1")], TestContext.Current.CancellationToken);

        _ = Assert.Single(_quarantine.Items);
        Assert.Equal([ChangeFeedQuarantineReason.Permanent], _metrics.QuarantineReasons);
    }

    [Fact]
    public async Task UsesAChangeToTheOptionsInTheNextBatch()
    {
        var processor = CreateBatchProcessor();
        _itemProcessor.Fallback = _ => new TimeoutException();

        foreach (var attempts in new[] { 3, 1 })
        {
            _options.MaxAttempts = attempts;
            var before = _itemProcessor.Attempts;

            _ = await Assert.ThrowsAsync<ChangeFeedBatchFailedException>(() => processor.ProcessBatchAsync(
                _itemProcessor, LeaseToken, [TestDocuments.Order("order-1")], TestContext.Current.CancellationToken));

            Assert.Equal(attempts, _itemProcessor.Attempts - before);
        }
    }

    [Fact]
    public void ChecksValidSettingsWithoutAllocating()
    {
        Assert.Null(BatchSettingsValidation.FindFailures(_options));

        var before = AllocationCounter.Start();
        var failures = BatchSettingsValidation.FindFailures(_options);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Null(failures);
        Assert.Equal(0, allocated);
    }

    private static async Task<Outcome> RunScenarioAsync(
        Func<FakeQuarantineStore, ChangeFeedBatchProcessor> create,
        string scenario)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var store = new FakeQuarantineStore();
        var itemProcessor = new ScriptedItemProcessor();

        switch (scenario)
        {
            case "recovers":
                _ = itemProcessor.ThenThrows(new TimeoutException());
                break;
            case "permanent":
                _ = itemProcessor.ThenThrows(ChangeFeedItemException.Permanent("Unknown type."));
                break;
            case "bad request":
                _ = itemProcessor.ThenThrows(
                    new CosmosException("Bad request.", HttpStatusCode.BadRequest, 0, "activity", 0));
                break;
            case "transient":
                itemProcessor.Fallback = _ => new TimeoutException();
                break;
            case "canceled before":
                await cancellation.CancelAsync().ConfigureAwait(false);
                break;
            case "canceled during":
                itemProcessor.Fallback = _ =>
                {
                    cancellation.Cancel();
                    return null;
                };
                break;
            default:
                break;
        }

        var first = scenario == "malformed"
            ? JsonElement.Parse("""{ "partition": "p" }""")
            : TestDocuments.Order("order-1");
        var exception = await Record.ExceptionAsync(() => create(store).ProcessBatchAsync(
            itemProcessor, LeaseToken, [first, TestDocuments.Order("order-2")], cancellation.Token)).ConfigureAwait(false);

        return new Outcome(itemProcessor.Attempts, itemProcessor.Processed.Count, store.Items.Count, exception?.GetType());
    }

    private Task RunAsync(params JsonElement[] documents)
    {
        return CreateBatchProcessor().ProcessBatchAsync(
            _itemProcessor, LeaseToken, documents, TestContext.Current.CancellationToken);
    }

    private ChangeFeedBatchProcessor CreateBatchProcessor(
        IChangeFeedFailureClassifier? classifier = null,
        IChangeFeedMetrics? metrics = null,
        TimeProvider? timeProvider = null)
    {
        return new ChangeFeedBatchProcessor(
            ProcessorName,
            _options,
            _quarantine,
            classifier ?? ChangeFeedFailureClassifier.Default,
            metrics ?? _metrics,
            timeProvider ?? TimeProvider.System,
            NullLogger.Instance);
    }

    private sealed record Outcome(int Attempts, int Processed, int Quarantined, Type? Exception);

    /// <summary>
    /// Records each delay, and does not wait for it.
    /// </summary>
    private sealed class ImpatientTimeProvider : TimeProvider
    {
        public List<TimeSpan> Delays { get; } = [];

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Delays.Add(dueTime);
            return base.CreateTimer(callback, state, TimeSpan.Zero, period);
        }
    }

    private sealed class Contrary : IChangeFeedFailureClassifier
    {
        public int Calls { get; private set; }

        public ChangeFeedItemFailureKind Classify(Exception exception)
        {
            Calls++;
            return exception is ChangeFeedItemException { Kind: ChangeFeedItemFailureKind.Transient }
                ? ChangeFeedItemFailureKind.Permanent
                : ChangeFeedItemFailureKind.Transient;
        }
    }

    private sealed class FailingMetrics : IChangeFeedMetrics
    {
        public void RecordProcessed(string processorName)
        {
            throw new JsonException();
        }

        public void RecordRetry(string processorName)
        {
            throw new JsonException();
        }

        public void RecordQuarantined(string processorName, ChangeFeedQuarantineReason reason)
        {
            throw new JsonException();
        }

        public void RecordBatchFailed(string processorName)
        {
            throw new JsonException();
        }

        public void RecordBatchProcessed(string processorName, int itemCount)
        {
            throw new JsonException();
        }

        public void RecordProcessedTimestamp(string processorName, DateTimeOffset timestamp)
        {
            throw new JsonException();
        }

        public void RecordEstimatedPendingItems(string processorName, long pendingItems)
        {
            throw new JsonException();
        }
    }

    private sealed class NotSupportedIsPermanent : ChangeFeedFailureClassifier
    {
        public override ChangeFeedItemFailureKind Classify(Exception exception)
        {
            return exception is NotSupportedException
                ? ChangeFeedItemFailureKind.Permanent
                : base.Classify(exception);
        }
    }

    private sealed class FailsOnce : JsonConverter<Uri>
    {
        private bool _failed;

        public override Uri Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (!_failed)
            {
                _failed = true;
                throw new TimeoutException("The lookup timed out.");
            }

            reader.Skip();
            return new Uri("https://example.com");
        }

        public override void Write(Utf8JsonWriter writer, Uri value, JsonSerializerOptions options)
        {
            throw new NotSupportedException();
        }
    }
}
