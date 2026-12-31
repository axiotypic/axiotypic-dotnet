// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Cancels work that is already running.</summary>
internal static class Canceler
{
    /// <summary>Gets a token that is canceled after a wait, by a thread of its own.</summary>
    /// <remarks>
    /// A timer or <see cref="Task.Delay(int)"/> needs a thread from the pool. Other tests can hold all of those for longer than
    /// the work takes.
    /// </remarks>
    public static CancellationToken CancelAfter(int milliseconds)
    {
        var source = new CancellationTokenSource();
        new Thread(() =>
        {
            using (source)
            {
                Thread.Sleep(milliseconds);
                source.Cancel();
            }
        })
        { IsBackground = true }.Start();
        return source.Token;
    }
}
