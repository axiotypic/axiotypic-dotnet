// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Processes the items of one change feed, one at a time.
/// </summary>
/// <remarks>
/// <para>
/// Delivery is <b>at least once</b>, and ordered only within a partition key value. An implementation
/// must be idempotent, because an item can arrive again after a failed batch, a restart or a change of
/// lease owner. Items from different partitions can arrive in either order.
/// </para>
/// <para>
/// Throw <see cref="ChangeFeedItemException"/> to classify a failure. The registered
/// <see cref="IChangeFeedFailureClassifier"/> classifies any other exception.
/// </para>
/// <para>
/// <see cref="ChangeFeedServiceCollectionExtensions.AddCosmosChangeFeedProcessor"/> registers the
/// implementation as a scoped service. Each batch has a scope of its own.
/// </para>
/// </remarks>
public interface IChangeFeedItemProcessor
{
    /// <summary>
    /// Processes <paramref name="item"/>, or throws.
    /// </summary>
    /// <param name="item">The item to process.</param>
    /// <param name="cancellationToken">Canceled when the host shuts down or loses the lease to another instance.
    /// Whether the implementation then returns or throws, the batch is not checkpointed, and its items are delivered
    /// again. That does not count as a failure.</param>
    /// <returns>A task that completes when the item has been processed.</returns>
    ValueTask ProcessAsync(ChangeFeedItem item, CancellationToken cancellationToken);
}
