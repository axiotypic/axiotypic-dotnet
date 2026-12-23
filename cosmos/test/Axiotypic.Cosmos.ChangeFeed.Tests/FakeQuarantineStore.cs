// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;

namespace Axiotypic.Cosmos.ChangeFeed.Tests;

internal sealed class FakeQuarantineStore : IChangeFeedQuarantineStore
{
    public ConcurrentQueue<QuarantinedChangeFeedItem> Items { get; } = new();

    public Exception? Throws { get; set; }

    /// <summary>
    /// Runs before the store does anything else.
    /// </summary>
    public Action? Storing { get; set; }

    public ValueTask QuarantineAsync(QuarantinedChangeFeedItem item, CancellationToken cancellationToken)
    {
        Storing?.Invoke();

        if (Throws is not null)
        {
            throw Throws;
        }

        Items.Enqueue(item);
        return ValueTask.CompletedTask;
    }
}
