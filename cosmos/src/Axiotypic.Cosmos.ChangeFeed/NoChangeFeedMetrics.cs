// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Records nothing, for a <see cref="ChangeFeedBatchProcessor"/> that is given no metrics.
/// </summary>
internal sealed class NoChangeFeedMetrics : IChangeFeedMetrics
{
    public static readonly NoChangeFeedMetrics Instance = new();

    private NoChangeFeedMetrics()
    {
    }

    public void RecordProcessed(string processorName)
    {
    }

    public void RecordRetry(string processorName)
    {
    }

    public void RecordQuarantined(string processorName, ChangeFeedQuarantineReason reason)
    {
    }

    public void RecordBatchFailed(string processorName)
    {
    }

    public void RecordBatchProcessed(string processorName, int itemCount)
    {
    }

    public void RecordProcessedTimestamp(string processorName, DateTimeOffset timestamp)
    {
    }

    public void RecordEstimatedPendingItems(string processorName, long pendingItems)
    {
    }
}
