// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.ChangeFeed.Tests;

/// <summary>
/// An item processor that throws, or does not, as a script says.
/// </summary>
internal sealed class ScriptedItemProcessor : IChangeFeedItemProcessor
{
    private readonly Queue<Exception?> _script = new();

    public List<ChangeFeedItem> Processed { get; } = [];

    public int Attempts { get; private set; }

    /// <summary>
    /// What to throw, if anything, once the script has run out.
    /// </summary>
    public Func<ChangeFeedItem, Exception?>? Fallback { get; set; }

    public ScriptedItemProcessor ThenThrows(Exception exception)
    {
        _script.Enqueue(exception);
        return this;
    }

    public ScriptedItemProcessor ThenSucceeds()
    {
        _script.Enqueue(null);
        return this;
    }

    public ValueTask ProcessAsync(ChangeFeedItem item, CancellationToken cancellationToken)
    {
        Attempts++;

        if ((_script.TryDequeue(out var scripted) ? scripted : Fallback?.Invoke(item)) is { } exception)
        {
            throw exception;
        }

        Processed.Add(item);
        return ValueTask.CompletedTask;
    }
}
