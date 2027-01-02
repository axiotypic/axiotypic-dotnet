// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Records what the change feed processors in a host do.
/// </summary>
/// <remarks>
/// The default implementation publishes the instruments named here on a
/// <see cref="System.Diagnostics.Metrics.Meter"/>. Each name starts with
/// <see cref="ChangeFeedMetricsOptions.InstrumentPrefix"/>, and each measurement has a <c>processor</c> tag.
/// An exception from an implementation is logged, and does not change what happens to an item or a batch.
/// <para>
/// An implementation must be thread-safe. All the processors in a host share one instance, and each can call it from
/// several batches and from its lag estimate at the same time.
/// </para>
/// </remarks>
public interface IChangeFeedMetrics
{
    /// <summary>
    /// Records that an item was processed (<c>items.processed</c>).
    /// </summary>
    /// <param name="processorName">The processor name.</param>
    void RecordProcessed(string processorName);

    /// <summary>
    /// Records that an attempt failed and the item will be retried (<c>items.retries</c>).
    /// </summary>
    /// <param name="processorName">The processor name.</param>
    void RecordRetry(string processorName);

    /// <summary>
    /// Records that an item was quarantined (<c>items.quarantined</c>).
    /// </summary>
    /// <param name="processorName">The processor name.</param>
    /// <param name="reason">Why the item was quarantined. The default implementation publishes it as the
    /// <c>reason</c> tag, <c>permanent</c> or <c>malformed</c>. A later version can add a value, so count the item even
    /// if you do not know its reason. The default implementation then publishes <c>unknown</c>.</param>
    void RecordQuarantined(string processorName, ChangeFeedQuarantineReason reason);

    /// <summary>
    /// Records that a batch failed and will be delivered again (<c>batches.failed</c>).
    /// </summary>
    /// <param name="processorName">The processor name.</param>
    void RecordBatchFailed(string processorName);

    /// <summary>
    /// Records that every item in a batch was processed or quarantined (<c>batches.processed</c>).
    /// </summary>
    /// <param name="processorName">The processor name.</param>
    /// <param name="itemCount">The number of items in the batch. The default implementation ignores it.</param>
    void RecordBatchProcessed(string processorName, int itemCount);

    /// <summary>
    /// Records when the server last wrote an item that was processed. The default implementation reports
    /// the age of the newest one (<c>last_processed_age</c>).
    /// </summary>
    /// <param name="processorName">The processor name.</param>
    /// <param name="timestamp">When the server last wrote the item.</param>
    void RecordProcessedTimestamp(string processorName, DateTimeOffset timestamp);

    /// <summary>
    /// Records the Cosmos SDK's estimate of how many items the processor has yet to read
    /// (<c>estimated_pending_items</c>). It counts one for each lease with no saved position.
    /// </summary>
    /// <param name="processorName">The processor name.</param>
    /// <param name="pendingItems">The estimated number of items.</param>
    void RecordEstimatedPendingItems(string processorName, long pendingItems);
}
