// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Options;

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// The default <see cref="IChangeFeedMetrics"/>, over a <see cref="Meter"/> from the host's
/// <see cref="IMeterFactory"/>.
/// </summary>
internal sealed class ChangeFeedMetrics : IChangeFeedMetrics
{
    private readonly Counter<long> _processed;
    private readonly Counter<long> _retries;
    private readonly Counter<long> _quarantined;
    private readonly Counter<long> _batchesFailed;
    private readonly Counter<long> _batchesProcessed;
    private readonly TimeProvider _timeProvider;

    // One entry for each processor. The processors write them and the metrics collection thread reads them.
    private readonly ConcurrentDictionary<string, DateTimeOffset> _lastProcessed = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, long> _pendingItems = new(StringComparer.Ordinal);

    public ChangeFeedMetrics(
        IMeterFactory meterFactory,
        IOptions<ChangeFeedMetricsOptions> options,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);

        var meterName = options.Value.MeterName;
        var prefix = options.Value.InstrumentPrefix;

        if (string.IsNullOrWhiteSpace(meterName) || string.IsNullOrWhiteSpace(prefix))
        {
            throw new OptionsValidationException(
                Options.DefaultName,
                typeof(ChangeFeedMetricsOptions),
                [$"{nameof(ChangeFeedMetricsOptions.MeterName)} and "
                    + $"{nameof(ChangeFeedMetricsOptions.InstrumentPrefix)} are required."]);
        }

        _timeProvider = timeProvider;

#pragma warning disable CA2000 // Dispose objects before losing scope. The factory disposes the meter.
        var meter = meterFactory.Create(meterName);
#pragma warning restore CA2000

        _processed = meter.CreateCounter<long>(
            $"{prefix}.items.processed",
            description: "Change feed items processed successfully");

        _retries = meter.CreateCounter<long>(
            $"{prefix}.items.retries",
            description: "Attempts to process a change feed item that failed transiently and were retried");

        _quarantined = meter.CreateCounter<long>(
            $"{prefix}.items.quarantined",
            description: "Change feed items quarantined because they can never be processed");

        _batchesFailed = meter.CreateCounter<long>(
            $"{prefix}.batches.failed",
            description: "Change feed batches that failed, were not checkpointed and will be delivered again");

        _batchesProcessed = meter.CreateCounter<long>(
            $"{prefix}.batches.processed",
            description: "Change feed batches with every item processed or quarantined");

        _ = meter.CreateObservableGauge(
            $"{prefix}.last_processed_age",
            ObserveLastProcessedAge,
            unit: "s",
            description: "Time since the server wrote the newest item that was processed");

        _ = meter.CreateObservableGauge(
            $"{prefix}.estimated_pending_items",
            ObservePendingItems,
            description: "Estimated change feed items that the processor has yet to read");
    }

    public void RecordProcessed(string processorName)
    {
        _processed.Add(1, ProcessorTag(processorName));
    }

    public void RecordRetry(string processorName)
    {
        _retries.Add(1, ProcessorTag(processorName));
    }

    public void RecordQuarantined(string processorName, ChangeFeedQuarantineReason reason)
    {
        _quarantined.Add(1, ProcessorTag(processorName), new KeyValuePair<string, object?>("reason", ReasonTag(reason)));
    }

    public void RecordBatchFailed(string processorName)
    {
        _batchesFailed.Add(1, ProcessorTag(processorName));
    }

    public void RecordBatchProcessed(string processorName, int itemCount)
    {
        // Not tagged with the item count, which would make a time series for each size of batch.
        _batchesProcessed.Add(1, ProcessorTag(processorName));
    }

    public void RecordProcessedTimestamp(string processorName, DateTimeOffset timestamp)
    {
        _ = _lastProcessed.AddOrUpdate(
            processorName,
            static (_, added) => added,
            static (_, existing, added) => added > existing ? added : existing,
            timestamp);
    }

    public void RecordEstimatedPendingItems(string processorName, long pendingItems)
    {
        _pendingItems[processorName] = pendingItems;
    }

    private static KeyValuePair<string, object?> ProcessorTag(string processorName)
    {
        return new KeyValuePair<string, object?>("processor", processorName);
    }

    // Written out, because dashboards and alerts depend on these values and the enum's own names have capitals.
    private static string ReasonTag(ChangeFeedQuarantineReason reason)
    {
        return reason switch
        {
            ChangeFeedQuarantineReason.Permanent => "permanent",
            ChangeFeedQuarantineReason.Malformed => "malformed",
            _ => "unknown",
        };
    }

    private IEnumerable<Measurement<double>> ObserveLastProcessedAge()
    {
        var now = _timeProvider.GetUtcNow();

        foreach (var (processorName, timestamp) in _lastProcessed)
        {
            yield return new Measurement<double>(
                Math.Max(0, (now - timestamp).TotalSeconds),
                ProcessorTag(processorName));
        }
    }

    private IEnumerable<Measurement<long>> ObservePendingItems()
    {
        foreach (var (processorName, pending) in _pendingItems)
        {
            yield return new Measurement<long>(pending, ProcessorTag(processorName));
        }
    }
}
