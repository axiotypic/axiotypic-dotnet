// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;

namespace Axiotypic.Cosmos.ChangeFeed.Tests;

/// <summary>
/// Records what every <see cref="RecordingItemProcessor"/> in a host receives, and says how to handle it.
/// </summary>
internal sealed class ItemRecorder
{
    public ConcurrentQueue<ChangeFeedItem> Items { get; } = new();

    /// <summary>
    /// The item processors that the host created.
    /// </summary>
    public ConcurrentQueue<RecordingItemProcessor> Processors { get; } = new();

    public Func<ChangeFeedItem, CancellationToken, Task>? Handle { get; set; }

    public IEnumerable<string> Ids => Items.Select(item => item.Provenance.Id);
}

internal sealed class RecordingItemProcessor : IChangeFeedItemProcessor
{
    private readonly ItemRecorder _recorder;

    public RecordingItemProcessor(ItemRecorder recorder)
    {
        _recorder = recorder;
        recorder.Processors.Enqueue(this);
    }

    public async ValueTask ProcessAsync(ChangeFeedItem item, CancellationToken cancellationToken)
    {
        _recorder.Items.Enqueue(item);

        if (_recorder.Handle is { } handle)
        {
            await handle(item, cancellationToken).ConfigureAwait(false);
        }
    }
}
