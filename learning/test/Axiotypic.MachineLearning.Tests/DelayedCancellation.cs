// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;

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

    /// <summary>Asserts that a calculation throws if the request comes after about a third of its time.</summary>
    /// <remarks>
    /// The speed of the machine and of the build decides how long that is, so this times the calculation first. A busy
    /// machine can still delay the request until the calculation has ended. That shows nothing, so this then tries again
    /// and asks sooner.
    /// </remarks>
    internal static async Task AssertStopsAsync(Action<CancellationToken> calculation)
    {
        // The first run includes compilation.
        var delay = TimeSpan.MaxValue;
        for (var i = 0; i < 2; i++)
        {
            var start = Stopwatch.GetTimestamp();
            calculation(TestContext.Current.CancellationToken);
            var third = Stopwatch.GetElapsedTime(start) / 3;
            delay = third < delay ? third : delay;
        }

        for (var attempt = 0; attempt < 20; attempt++)
        {
            var stopped = false;
            await RunAsync(delay, token =>
            {
                try
                {
                    calculation(token);
                    Assert.False(token.IsCancellationRequested, "The calculation ignored the request.");
                }
                catch (OperationCanceledException)
                {
                    stopped = true;
                }
            }).ConfigureAwait(true);
            if (stopped)
            {
                return;
            }

            delay /= 2;
        }

        Assert.Fail("Each request came after the calculation had ended.");
    }
}
