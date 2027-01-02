// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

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
/// <para>
/// It keeps a reference to the options and does not copy them. A change to them applies from the next batch, which
/// checks them again. Do not change them while a batch is running.
/// </para>
/// </remarks>
public sealed class ChangeFeedBatchProcessor
{
    private readonly string _processorName;
    private readonly ChangeFeedHostOptions _options;
    private readonly IChangeFeedQuarantineStore _quarantineStore;
    private readonly IChangeFeedFailureClassifier _classifier;
    private readonly GuardedChangeFeedMetrics _metrics;
    private readonly QuarantineRecordFactory _records;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance that uses <see cref="ChangeFeedFailureClassifier.Default"/> and the system clock, and
    /// records no metrics or logs.
    /// </summary>
    /// <remarks>
    /// Retry delays take real time. In a test, set <see cref="ChangeFeedHostOptions.RetryDelay"/> to zero, or use the
    /// other constructor with a clock of your own.
    /// </remarks>
    /// <param name="processorName">The processor name to use in quarantine records and exceptions.</param>
    /// <param name="options">The processor's options. The other constructor lists the settings that are checked.</param>
    /// <param name="quarantineStore">The quarantine store, which receives each item that can never be
    /// processed.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="processorName"/> is empty or white space, or a setting in
    /// <paramref name="options"/> is outside its limits. The message names each such setting.</exception>
    public ChangeFeedBatchProcessor(
        string processorName,
        ChangeFeedHostOptions options,
        IChangeFeedQuarantineStore quarantineStore)
        : this(
            processorName,
            options,
            quarantineStore,
            ChangeFeedFailureClassifier.Default,
            NoChangeFeedMetrics.Instance,
            TimeProvider.System,
            NullLogger.Instance)
    {
    }

    /// <summary>
    /// Initializes a new instance with its own classifier, metrics, clock and logger.
    /// </summary>
    /// <param name="processorName">The processor name to use in quarantine records, metrics and logs.</param>
    /// <param name="options">The processor's options. Only the settings that apply to a batch are checked:
    /// <see cref="ChangeFeedHostOptions.MaxAttempts"/>, <see cref="ChangeFeedHostOptions.RetryDelay"/>,
    /// <see cref="ChangeFeedHostOptions.MaxRetryDelay"/>,
    /// <see cref="ChangeFeedHostOptions.MaxQuarantinedDocumentBytes"/> and
    /// <see cref="ChangeFeedHostOptions.QuarantineTimeToLive"/>. They have the same limits as in a host. For a single
    /// attempt, set <see cref="ChangeFeedHostOptions.MaxAttempts"/> to 1.</param>
    /// <param name="quarantineStore">The quarantine store.</param>
    /// <param name="classifier">The failure classifier.</param>
    /// <param name="metrics">The metrics.</param>
    /// <param name="timeProvider">The time provider, which also times the retry delays.</param>
    /// <param name="logger">The logger.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="processorName"/> is empty or white space, or a setting in
    /// <paramref name="options"/> is outside its limits. The message names each such setting.</exception>
    // ActivatorUtilities.CreateFactory throws if both constructors fit the arguments and neither is marked. Marking this
    // one also means that registered services are used and not silently replaced by the defaults.
    [ActivatorUtilitiesConstructor]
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

        if (BatchSettingsValidation.FindFailures(options) is { } failures)
        {
            throw new ArgumentException(string.Join(' ', failures), nameof(options));
        }

        _processorName = processorName;
        _options = options;
        _quarantineStore = quarantineStore;
        _classifier = classifier;
        _metrics = new GuardedChangeFeedMetrics(metrics, logger);
        _records = new QuarantineRecordFactory(processorName, options, timeProvider);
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
    /// abandoned, even if its last item was processed, and is not counted as failed.</param>
    /// <returns>A task that completes when the batch can be checkpointed. If it fails, the batch must be
    /// delivered again.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled. If that
    /// interrupts the quarantine store, whatever the store throws is thrown instead.</exception>
    /// <exception cref="ChangeFeedBatchFailedException">An item still failed transiently after
    /// <see cref="ChangeFeedHostOptions.MaxAttempts"/> attempts.</exception>
    /// <exception cref="InvalidOperationException">The options were changed after the constructor checked them, and a
    /// setting is now outside its limits. No item was processed or quarantined. A quarantine store can also throw this
    /// exception.</exception>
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
            cancellationToken.ThrowIfCancellationRequested();

            if (BatchSettingsValidation.FindFailures(_options) is { } failures)
            {
                throw new InvalidOperationException(string.Join(' ', failures));
            }

            foreach (var document in changes)
            {
                await ProcessItemAsync(itemProcessor, document, leaseToken, cancellationToken).ConfigureAwait(false);

                // After the last item too. The quarantine store can return without storing a record when it is canceled.
                cancellationToken.ThrowIfCancellationRequested();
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
            var malformed = _records.CreateForMalformedDocument(document, leaseToken);

            ChangeFeedLog.QuarantiningMalformedItem(_logger, _processorName, malformed.Source.Id);

            await QuarantineAsync(malformed, ChangeFeedQuarantineReason.Malformed, cancellationToken)
                .ConfigureAwait(false);

            return;
        }

        var item = new ChangeFeedItem(document, provenance);
        List<ChangeFeedProcessingAttempt>? attempts = null;

        for (var attempt = 1; ; attempt++)
        {
            var exception = await TryProcessAsync(itemProcessor, item, cancellationToken).ConfigureAwait(false);

            // Before the result is used. The item processor can return early when it is canceled, and some clients
            // report a cancellation as an exception of their own.
            cancellationToken.ThrowIfCancellationRequested();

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

            // The item processor's own classification comes before the classifier's.
            var kind = exception is ChangeFeedItemException classified
                ? classified.Kind
                : _classifier.Classify(exception);

            attempts ??= [];
            attempts.Add(_records.CreateAttempt(attempt, kind, exception));

            if (kind == ChangeFeedItemFailureKind.Permanent)
            {
                var record = _records.CreateForFailure(document, provenance, attempts);

                ChangeFeedLog.QuarantiningPermanentFailure(
                    _logger, _processorName, provenance.Id, record.Source.DocumentType ?? "(none)", exception);

                await QuarantineAsync(record, ChangeFeedQuarantineReason.Permanent, cancellationToken)
                    .ConfigureAwait(false);

                return;
            }

            if (attempt >= _options.MaxAttempts)
            {
                ChangeFeedLog.BatchFailedAfterRetries(_logger, _processorName, provenance.Id, attempt);

                throw new ChangeFeedBatchFailedException(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Processor '{_processorName}' could not process item '{provenance.Id}' after {attempt} attempts. The batch was not checkpointed and will be redelivered."),
                    exception);
            }

            _metrics.RecordRetry(_processorName);

            var delay = RetryBackoff.NextDelay(attempt, _options.RetryDelay, _options.MaxRetryDelay);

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
        QuarantinedChangeFeedItem record,
        ChangeFeedQuarantineReason reason,
        CancellationToken cancellationToken)
    {
        // A failure here must fail the batch. Otherwise the feed would skip the item without a record of it.
        await _quarantineStore.QuarantineAsync(record, cancellationToken).ConfigureAwait(false);

        _metrics.RecordQuarantined(_processorName, reason);

        ChangeFeedLog.QuarantinedItem(_logger, _processorName, record.Source.Id, record.Id, record.Reason);
    }
}
