// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Stores an item that can never be processed, before the batch that delivered it is checkpointed.
/// </summary>
/// <remarks>
/// The host uses a <see cref="CosmosChangeFeedQuarantineStore"/> over the container that
/// <see cref="ChangeFeedHostOptions.QuarantineContainerName"/> names. To store records elsewhere, or to
/// do more than store them, register an implementation as a keyed singleton whose key is the processor
/// name.
/// </remarks>
public interface IChangeFeedQuarantineStore
{
    /// <summary>
    /// Stores <paramref name="item"/> durably, or throws.
    /// </summary>
    /// <remarks>
    /// Let a failure propagate. The host then fails the batch, so that no item is skipped without a
    /// record. The same item can arrive more than once, so storing it again must succeed.
    /// </remarks>
    /// <param name="item">The quarantine record.</param>
    /// <param name="cancellationToken">Canceled when the host shuts down or loses the lease to another
    /// instance.</param>
    /// <returns>A task that completes when the record is durable.</returns>
    ValueTask QuarantineAsync(QuarantinedChangeFeedItem item, CancellationToken cancellationToken);
}
