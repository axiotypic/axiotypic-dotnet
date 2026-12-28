// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.ExceptionServices;

namespace Axiotypic.Numerics.Statistics;

/// <summary>Runs numbered replicates on one or more workers.</summary>
/// <remarks>A replicate must depend on its number alone, so that the number of workers cannot change a result.</remarks>
internal static class ReplicateLoop
{
    internal static void ValidateWorkers(int maxDegreeOfParallelism)
    {
        if (maxDegreeOfParallelism is 0 or < -1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxDegreeOfParallelism), maxDegreeOfParallelism,
                "Use a positive number of workers, or -1 for no limit.");
        }
    }

    /// <summary>Runs every replicate, or throws what the first one to fail threw.</summary>
    /// <remarks>If a replicate fails and the token is canceled, the failure is the one to report.</remarks>
    /// <param name="count">The number of replicates.</param>
    /// <param name="maxDegreeOfParallelism">The most workers at once, or -1 for no limit. One worker uses the calling thread.</param>
    /// <param name="start">Creates the buffers of a worker.</param>
    /// <param name="replicate">Runs one replicate with the buffers of its worker.</param>
    /// <param name="finish">Collects what a worker counted. Workers can call it at the same time.</param>
    /// <param name="progress">Counts replicates that return, or null for an unobserved loop.</param>
    /// <param name="cancellationToken">Stops the loop before the next replicate.</param>
    internal static void Run<TWorker>(int count, int maxDegreeOfParallelism, Func<TWorker> start,
        Action<int, TWorker> replicate, Action<TWorker>? finish, ResamplingProgress? progress,
        CancellationToken cancellationToken)
        where TWorker : class
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (maxDegreeOfParallelism == 1)
        {
            var worker = start();
            for (var i = 0; i < count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                replicate(i, worker);
                progress?.CompleteReplicate();
            }

            // The last replicate can cancel the token.
            cancellationToken.ThrowIfCancellationRequested();
            finish?.Invoke(worker);
            return;
        }

        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = maxDegreeOfParallelism,
            CancellationToken = cancellationToken,
        };
        var gate = new Lock();
        var first = count;
        ExceptionDispatchInfo? failure = null;
        try
        {
            Parallel.For(0, count, options, () => (TWorker?)null, Replicate, worker =>
            {
                if (worker is not null)
                {
                    finish?.Invoke(worker);
                }
            });
        }
        catch (OperationCanceledException) when (failure is not null)
        {
            // The failure says more than the cancellation, and one worker would report it.
        }

        failure?.Throw();
        cancellationToken.ThrowIfCancellationRequested();

        TWorker? Replicate(int i, ParallelLoopState state, TWorker? worker)
        {
            // CancelAsync changes the token before it runs the callback that stops Parallel.For.
            if (cancellationToken.IsCancellationRequested)
            {
                state.Break();
                return worker;
            }

            try
            {
                // Parallel.For would wrap an exception, such as a lack of memory, if it created the buffers.
                worker ??= start();
                replicate(i, worker);
                progress?.CompleteReplicate();
            }
            catch (OperationCanceledException error) when (cancellationToken.IsCancellationRequested
                && error.CancellationToken == cancellationToken)
            {
                // A statistic that checks the caller's token must not hide a failure on another worker.
                state.Break();
            }
#pragma warning disable CA1031 // The exception is rethrown after the loop.
            catch (Exception error)
#pragma warning restore CA1031
            {
                lock (gate)
                {
                    if (i < first)
                    {
                        first = i;
                        failure = ExceptionDispatchInfo.Capture(error);
                    }
                }

                // Break still runs every earlier replicate, so timing cannot change which failure is reported.
                state.Break();
            }

            return worker;
        }
    }
}
