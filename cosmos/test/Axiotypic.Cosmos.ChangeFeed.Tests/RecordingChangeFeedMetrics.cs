// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.ChangeFeed.Tests;

internal sealed class RecordingChangeFeedMetrics : IChangeFeedMetrics
{
    private long _estimatedPendingItems = -1;

    public int Processed { get; private set; }

    public int Retries { get; private set; }

    public int BatchesFailed { get; private set; }

    public int BatchesProcessed { get; private set; }

    public List<ChangeFeedQuarantineReason> QuarantineReasons { get; } = [];

    public List<DateTimeOffset> ProcessedTimestamps { get; } = [];

    /// <summary>
    /// The latest estimate, or -1 before the first one.
    /// </summary>
    public long EstimatedPendingItems => Volatile.Read(ref _estimatedPendingItems);

    public void RecordProcessed(string processorName)
    {
        Processed++;
    }

    public void RecordRetry(string processorName)
    {
        Retries++;
    }

    public void RecordQuarantined(string processorName, ChangeFeedQuarantineReason reason)
    {
        QuarantineReasons.Add(reason);
    }

    public void RecordBatchFailed(string processorName)
    {
        BatchesFailed++;
    }

    public void RecordBatchProcessed(string processorName, int itemCount)
    {
        BatchesProcessed++;
    }

    public void RecordProcessedTimestamp(string processorName, DateTimeOffset timestamp)
    {
        ProcessedTimestamps.Add(timestamp);
    }

    public void RecordEstimatedPendingItems(string processorName, long pendingItems)
    {
        Volatile.Write(ref _estimatedPendingItems, pendingItems);
    }
}
