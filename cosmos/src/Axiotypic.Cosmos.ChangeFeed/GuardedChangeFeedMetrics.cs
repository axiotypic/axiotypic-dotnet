// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.Extensions.Logging;

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Logs what another <see cref="IChangeFeedMetrics"/> throws, so that a measurement that cannot be recorded
/// does not change what happens to an item or a batch.
/// </summary>
internal sealed class GuardedChangeFeedMetrics : IChangeFeedMetrics
{
    private readonly IChangeFeedMetrics _inner;
    private readonly ILogger _logger;

    public GuardedChangeFeedMetrics(IChangeFeedMetrics inner, ILogger logger)
    {
        _inner = inner;
        _logger = logger;
    }

    public void RecordProcessed(string processorName)
    {
        Record(processorName, () => _inner.RecordProcessed(processorName));
    }

    public void RecordRetry(string processorName)
    {
        Record(processorName, () => _inner.RecordRetry(processorName));
    }

    public void RecordQuarantined(string processorName, string reasonKind)
    {
        Record(processorName, () => _inner.RecordQuarantined(processorName, reasonKind));
    }

    public void RecordBatchFailed(string processorName)
    {
        Record(processorName, () => _inner.RecordBatchFailed(processorName));
    }

    public void RecordBatchProcessed(string processorName, int itemCount)
    {
        Record(processorName, () => _inner.RecordBatchProcessed(processorName, itemCount));
    }

    public void RecordProcessedTimestamp(string processorName, DateTimeOffset timestamp)
    {
        Record(processorName, () => _inner.RecordProcessedTimestamp(processorName, timestamp));
    }

    public void RecordEstimatedPendingItems(string processorName, long pendingItems)
    {
        Record(processorName, () => _inner.RecordEstimatedPendingItems(processorName, pendingItems));
    }

    private void Record(string processorName, Action record)
    {
        try
        {
            record();
        }
#pragma warning disable CA1031 // Do not catch general exception types. An implementation can throw anything.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            ChangeFeedLog.RecordMetricFailed(_logger, processorName, exception);
        }
    }
}
