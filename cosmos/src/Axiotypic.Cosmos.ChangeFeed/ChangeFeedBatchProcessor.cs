// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Processes one delivered batch, item by item, with the retries, quarantine and metrics that the host
/// applies.
/// </summary>
/// <remarks>
/// <para>
/// Each item ends in one of three ways. It is processed. Or it is quarantined, because its failure would
/// recur however often it was delivered. Or the batch fails, so that the feed delivers it again. An item
/// is never skipped without a quarantine record.
/// </para>
/// <para>
/// <see cref="ChangeFeedServiceCollectionExtensions.AddCosmosChangeFeedProcessor"/> registers a host that
/// uses this class, so an application does not need to. It is public so that you can test an
/// <see cref="IChangeFeedItemProcessor"/> with it, without a Cosmos account.
/// </para>
/// </remarks>
public sealed class ChangeFeedBatchProcessor
{
    // Cosmos refuses an item with more than 128 levels of objects and arrays. The record around the document
    // is one of them.
    private const int MaxQuarantinedDocumentLevels = 127;

    // Cosmos refuses an item of more than 2 MB. This leaves room for the properties that it adds.
    private const int MaxRecordBytes = 2_000_000;

    // Limits the text that a record copies from an exception or from the document's type.
    private const int MaxTextLength = 1024;

    private readonly string _processorName;
    private readonly ChangeFeedHostOptions _options;
    private readonly IChangeFeedQuarantineStore _quarantineStore;
    private readonly IChangeFeedFailureClassifier _classifier;
    private readonly GuardedChangeFeedMetrics _metrics;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="processorName">The processor name to use in quarantine records, metrics and logs.</param>
    /// <param name="options">The processor's options.</param>
    /// <param name="quarantineStore">The quarantine store.</param>
    /// <param name="classifier">The failure classifier.</param>
    /// <param name="metrics">The metrics.</param>
    /// <param name="timeProvider">The time provider, which also times the retry delays.</param>
    /// <param name="logger">The logger.</param>
    public ChangeFeedBatchProcessor(
        string processorName,
        ChangeFeedHostOptions options,
        IChangeFeedQuarantineStore quarantineStore,
        IChangeFeedFailureClassifier classifier,
        IChangeFeedMetrics metrics,
        TimeProvider timeProvider,
        ILogger logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(processorName);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(quarantineStore);
        ArgumentNullException.ThrowIfNull(classifier);
        ArgumentNullException.ThrowIfNull(metrics);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _processorName = processorName;
        _options = options;
        _quarantineStore = quarantineStore;
        _classifier = classifier;
        _metrics = new GuardedChangeFeedMetrics(metrics, processorName, logger);
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>
    /// Processes or quarantines every item in <paramref name="changes"/>.
    /// </summary>
    /// <param name="itemProcessor">The item processor, from the batch's own service scope.</param>
    /// <param name="leaseToken">The lease that the batch was delivered under.</param>
    /// <param name="changes">The delivered documents, as raw JSON.</param>
    /// <param name="cancellationToken">Canceled when the host shuts down or loses the lease. The batch is then
    /// abandoned, and is not counted as failed.</param>
    /// <returns>A task that completes when the batch can be checkpointed. If it fails, the batch must be
    /// delivered again.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <exception cref="ChangeFeedBatchFailedException">An item still failed transiently after
    /// <see cref="ChangeFeedHostOptions.MaxAttempts"/> attempts.</exception>
    public async Task ProcessBatchAsync(
        IChangeFeedItemProcessor itemProcessor,
        string leaseToken,
        IReadOnlyCollection<JsonElement> changes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(itemProcessor);
        ArgumentNullException.ThrowIfNull(changes);

        try
        {
            foreach (var document in changes)
            {
                cancellationToken.ThrowIfCancellationRequested();

                await ProcessItemAsync(itemProcessor, document, leaseToken, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Counted here, not where the retries run out, because a quarantine record that cannot be
            // written also fails the batch. A canceled batch is delivered again, but it has not failed.
            _metrics.RecordBatchFailed(_processorName);
            throw;
        }

        _metrics.RecordBatchProcessed(_processorName, changes.Count);
    }

    private async Task ProcessItemAsync(
        IChangeFeedItemProcessor itemProcessor,
        JsonElement document,
        string leaseToken,
        CancellationToken cancellationToken)
    {
        var provenance = ChangeFeedItemProvenance.TryRead(
            document,
            _options.DatabaseName,
            _options.SourceContainerName,
            _options.SourcePartitionKeyPath,
            leaseToken);

        if (provenance is null)
        {
            // The document cannot be identified, so quarantine it under a hash of its content. Different
            // malformed documents then have different records, and the same one maps to its own.
            var hash = QuarantinedChangeFeedItem.ComputeDocumentHash(document);
            var malformed = CreateMalformedProvenance(hash, leaseToken);

            ChangeFeedLog.QuarantiningMalformedItem(_logger, _processorName, malformed.Id);

            await QuarantineAsync(
                document,
                malformed,
                attempts: [],
                reason: "The document has malformed provenance or no usable 'id' property.",
                reasonKind: "malformed",
                documentHash: hash,
                cancellationToken).ConfigureAwait(false);

            return;
        }

        var item = new ChangeFeedItem(document, provenance);
        List<ChangeFeedProcessingAttempt>? attempts = null;

        for (var attempt = 1; ; attempt++)
        {
            var exception = await TryProcessAsync(itemProcessor, item, cancellationToken).ConfigureAwait(false);

            if (exception is null)
            {
                _metrics.RecordProcessed(_processorName);

                if (provenance.Timestamp is { } timestamp)
                {
                    _metrics.RecordProcessedTimestamp(_processorName, timestamp);
                }

                if (attempt > 1)
                {
                    ChangeFeedLog.ItemRecoveredAfterRetries(_logger, _processorName, provenance.Id, attempt);
                }

                return;
            }

            // Whatever the item processor threw, it can be the result of the cancellation. Some clients report one
            // as an exception of their own.
            cancellationToken.ThrowIfCancellationRequested();

            // The item processor's own classification comes before the classifier's.
            var kind = exception is ChangeFeedItemException classified
                ? classified.Kind
                : _classifier.Classify(exception);

            attempts ??= [];
            attempts.Add(new ChangeFeedProcessingAttempt
            {
                Attempt = attempt,
                At = _timeProvider.GetUtcNow(),
                Kind = kind,
                ErrorType = exception.GetType().FullName ?? exception.GetType().Name,
                Error = BoundedMessage(exception.Message),
            });

            if (kind == ChangeFeedItemFailureKind.Permanent)
            {
                ChangeFeedLog.QuarantiningPermanentFailure(
                    _logger, _processorName, provenance.Id, Shorten(provenance.DocumentType) ?? "(none)", exception);

                await QuarantineAsync(
                    document,
                    provenance,
                    attempts,
                    reason: BoundedMessage(exception.Message),
                    reasonKind: "permanent",
                    documentHash: QuarantinedChangeFeedItem.ComputeDocumentHash(document),
                    cancellationToken).ConfigureAwait(false);

                return;
            }

            if (attempt >= _options.MaxAttempts)
            {
                ChangeFeedLog.BatchFailedAfterRetries(_logger, _processorName, provenance.Id, attempt);

                throw new ChangeFeedBatchFailedException(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Processor '{_processorName}' could not project item '{provenance.Id}' after {attempt} attempts. The batch was not checkpointed and will be redelivered."),
                    exception);
            }

            _metrics.RecordRetry(_processorName);

            var delay = NextRetryDelay(attempt);

            ChangeFeedLog.RetryingItem(_logger, _processorName, provenance.Id, attempt, delay, exception);

            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, _timeProvider, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    // Returns what the item processor threw. Nothing else belongs in the try block, because a failure there
    // would be recorded as the item's.
    private static async ValueTask<Exception?> TryProcessAsync(
        IChangeFeedItemProcessor itemProcessor,
        ChangeFeedItem item,
        CancellationToken cancellationToken)
    {
        try
        {
            await itemProcessor.ProcessAsync(item, cancellationToken).ConfigureAwait(false);
            return null;
        }
#pragma warning disable CA1031 // Do not catch general exception types. The item processor can throw anything.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            return exception;
        }
    }

    private async Task QuarantineAsync(
        JsonElement document,
        ChangeFeedItemProvenance provenance,
        List<ChangeFeedProcessingAttempt> attempts,
        string reason,
        string reasonKind,
        string documentHash,
        CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        var source = ShortenDocumentType(provenance);

        var record = CreateRecord(CanKeepDocument(document));

        // The document can be larger in the record than it was in the feed, because more of its text is escaped.
        if (!record.DocumentTruncated && GetSize(record) > MaxRecordBytes)
        {
            record = CreateRecord(keepDocument: false);
        }

        // A failure here must fail the batch. Otherwise the feed would skip the item without a record of it.
        await _quarantineStore.QuarantineAsync(record, cancellationToken).ConfigureAwait(false);

        _metrics.RecordQuarantined(_processorName, reasonKind);

        ChangeFeedLog.QuarantinedItem(_logger, _processorName, provenance.Id, record.Id, reason);

        QuarantinedChangeFeedItem CreateRecord(bool keepDocument) => new()
        {
            Id = QuarantinedChangeFeedItem.CreateId(_processorName, provenance),
            Partition = provenance.Partition,
            Processor = _processorName,
            ProcessorVersion = _options.ProcessorVersion,
            Source = source,
            Reason = reason,
            FirstFailure = attempts.Count > 0 ? attempts[0].At : now,
            LastFailure = attempts.Count > 0 ? attempts[^1].At : now,
            Quarantined = now,
            Attempts = attempts,
            Document = keepDocument ? document : null,
            DocumentTruncated = !keepDocument,
            DocumentHash = documentHash,
            DeliveredDocument = document,

            // Without a ttl, the record would expire with the container's DefaultTimeToLive if it has one.
            TimeToLive = _options.QuarantineTimeToLive is { } timeToLive
                ? (int)Math.Ceiling(timeToLive.TotalSeconds)
                : QuarantinedChangeFeedItem.NeverExpires,
        };
    }

    private static int GetSize(QuarantinedChangeFeedItem record)
    {
        return JsonSerializer
            .SerializeToUtf8Bytes(record, ChangeFeedJsonContext.Shared.QuarantinedChangeFeedItem)
            .Length;
    }

    // Cosmos limits the length of an id and a partition key value, but the type can be any text.
    private static ChangeFeedItemProvenance ShortenDocumentType(ChangeFeedItemProvenance provenance)
    {
        return provenance.DocumentType is not { Length: > MaxTextLength }
            ? provenance
            : new ChangeFeedItemProvenance
            {
                DatabaseName = provenance.DatabaseName,
                ContainerName = provenance.ContainerName,
                Partition = provenance.Partition,
                Id = provenance.Id,
                ETag = provenance.ETag,
                Timestamp = provenance.Timestamp,
                DocumentType = Shorten(provenance.DocumentType),
                DocumentVersion = provenance.DocumentVersion,
                LeaseToken = provenance.LeaseToken,
            };
    }

    private bool CanKeepDocument(JsonElement document)
    {
        if (_options.MaxQuarantinedDocumentBytes <= 0
            || document.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return false;
        }

        var raw = document.GetRawText();
        if (Encoding.UTF8.GetByteCount(raw) > _options.MaxQuarantinedDocumentBytes)
        {
            return false;
        }

        if (IsNestedDeeperThan(document, MaxQuarantinedDocumentLevels))
        {
            return false;
        }

        // Parsing accepts an escaped surrogate without its pair, but writing one fails. Only a document with
        // Unicode escapes can contain one.
        if (raw.Contains("\\u", StringComparison.Ordinal))
        {
            using var writer = new Utf8JsonWriter(Stream.Null);
            try
            {
                document.WriteTo(writer);
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        return true;
    }

    // Goes no deeper than the limit, however deep the document is.
    private static bool IsNestedDeeperThan(JsonElement element, int levels)
    {
        if (element.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
        {
            return false;
        }

        if (levels == 0)
        {
            return true;
        }

        if (element.ValueKind is JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                if (IsNestedDeeperThan(item, levels - 1))
                {
                    return true;
                }
            }

            return false;
        }

        foreach (var property in element.EnumerateObject())
        {
            if (IsNestedDeeperThan(property.Value, levels - 1))
            {
                return true;
            }
        }

        return false;
    }

    private ChangeFeedItemProvenance CreateMalformedProvenance(string hash, string? leaseToken)
    {
        return new ChangeFeedItemProvenance
        {
            DatabaseName = _options.DatabaseName,
            ContainerName = _options.SourceContainerName,
            Partition = ChangeFeedItemProvenance.UnknownPartition,
            Id = string.Create(CultureInfo.InvariantCulture, $"_malformed-{hash[..32]}"),
            LeaseToken = leaseToken,
        };
    }

    private TimeSpan NextRetryDelay(int attempt)
    {
        if (_options.RetryDelay <= TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        // In whole milliseconds, limited to what the random number generator accepts.
        var baseMilliseconds = (long)Math.Max(1, _options.RetryDelay.TotalMilliseconds);
        var shift = Math.Min(attempt - 1, 30);

        var exponential = baseMilliseconds <= int.MaxValue >> shift
            ? baseMilliseconds << shift
            : int.MaxValue;

        var ceiling = (int)Math.Clamp(
            Math.Min(exponential, (long)_options.MaxRetryDelay.TotalMilliseconds),
            0,
            int.MaxValue - 1);

        if (ceiling <= 0)
        {
            return TimeSpan.Zero;
        }

        // Full jitter keeps instances that fail together from retrying together. CA5394 rules out the
        // cheaper Random, although nothing here needs the delay to be unpredictable.
        return TimeSpan.FromMilliseconds(RandomNumberGenerator.GetInt32(0, ceiling + 1));
    }

    private static string BoundedMessage(string? message)
    {
        return string.IsNullOrEmpty(message) ? "(no message)" : Shorten(message);
    }

    [return: NotNullIfNotNull(nameof(text))]
    private static string? Shorten(string? text)
    {
        if (text is null || text.Length <= MaxTextLength)
        {
            return text;
        }

        var length = MaxTextLength;

        if (char.IsHighSurrogate(text[length - 1]) && char.IsLowSurrogate(text[length]))
        {
            length--;
        }

        return text[..length];
    }
}
