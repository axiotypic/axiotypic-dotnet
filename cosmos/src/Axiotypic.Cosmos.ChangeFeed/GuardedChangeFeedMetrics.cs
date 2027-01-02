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
        Record(processorName, 0, static (inner, name, _) => inner.RecordProcessed(name));
    }

    public void RecordRetry(string processorName)
    {
        Record(processorName, 0, static (inner, name, _) => inner.RecordRetry(name));
    }

    public void RecordQuarantined(string processorName, ChangeFeedQuarantineReason reason)
    {
        Record(processorName, reason, static (inner, name, why) => inner.RecordQuarantined(name, why));
    }

    public void RecordBatchFailed(string processorName)
    {
        Record(processorName, 0, static (inner, name, _) => inner.RecordBatchFailed(name));
    }

    public void RecordBatchProcessed(string processorName, int itemCount)
    {
        Record(processorName, itemCount, static (inner, name, count) => inner.RecordBatchProcessed(name, count));
    }

    public void RecordProcessedTimestamp(string processorName, DateTimeOffset timestamp)
    {
        Record(processorName, timestamp, static (inner, name, at) => inner.RecordProcessedTimestamp(name, at));
    }

    public void RecordEstimatedPendingItems(string processorName, long pendingItems)
    {
        Record(processorName, pendingItems, static (inner, name, items) => inner.RecordEstimatedPendingItems(name, items));
    }

    // Takes the value as an argument so that the lambdas are static. Two of these run for each item, and one that
    // captured the value would allocate each time.
    private void Record<TValue>(string processorName, TValue value, Action<IChangeFeedMetrics, string, TValue> record)
    {
        try
        {
            record(_inner, processorName, value);
        }
#pragma warning disable CA1031 // Do not catch general exception types. An implementation can throw anything.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            ChangeFeedLog.RecordMetricFailed(_logger, processorName, exception);
        }
    }
}
