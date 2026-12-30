// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Cancels a calculation while it runs.</summary>
internal static class DelayedCancellation
{
    /// <summary>Runs a calculation on the calling thread, and cancels its token after a delay.</summary>
    /// <remarks>
    /// The request comes from a thread outside the pool. A timer needs one from the pool, and other tests can keep the
    /// pool busy. The calculation could then end before the request, or never end.
    /// </remarks>
    internal static async Task RunAsync(TimeSpan delay, Action<CancellationToken> calculation)
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var request = Task.Factory.StartNew(() =>
        {
            Thread.Sleep(delay);
            source.Cancel();
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        try
        {
            calculation(source.Token);
        }
        finally
        {
            await request.ConfigureAwait(true);
        }
    }
}
