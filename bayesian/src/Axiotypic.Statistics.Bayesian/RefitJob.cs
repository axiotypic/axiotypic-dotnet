// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian;

// LOO, influence and cross-validation reserve every slot before starting any workers.
internal sealed class RefitJob
{
    internal RefitJob(int key, NutsOptions options, int index, ulong? originalSeed = null)
    {
        var seed = checked(options.Seed + (ulong)index);
        if (seed == originalSeed)
        {
            throw new ArgumentException("The refit streams overlap the original fit. Choose a different seed range.", nameof(options));
        }

        Key = key;
        Options = options with { Seed = seed, MaxDegreeOfParallelism = 1 };
        Streams = new PhiloxStreamRange(seed, InferenceOperation.Fit, options.Chains);
    }

    internal int Key { get; }
    internal NutsOptions Options { get; }
    internal PhiloxStreamRange Streams { get; }
    internal RefitStatus Status { get; private set; }
    internal SamplingCheck? Check { get; private set; }
    internal Exception? Failure { get; private set; }

    internal Posterior? CheckedFit(CompiledModel training, SamplingCheckOptions? checks, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var fit = training.Sample(Options, cancellationToken: token);
        token.ThrowIfCancellationRequested();
        Check = fit.CheckSampling(checks);
        token.ThrowIfCancellationRequested();
        return Check.Passed ? fit : null;
    }

    internal void Execute(Func<bool> work, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            Status = work() ? RefitStatus.Succeeded : RefitStatus.CheckFailed;
        }
        catch (OperationCanceledException error) when (token.IsCancellationRequested)
        {
            Status = RefitStatus.Canceled;
            Failure = error;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // An arbitrary caller-supplied rebuild can fail. Preserve the error and the other units' results.
            Status = RefitStatus.Failed;
            Failure = error;
        }
    }

    internal static void Run(RefitJob[] attempts, int workers, SamplingCheckOptions? checks,
        Action<RefitProgress>? progress, RefitStatus stage,
        Func<int, (CompiledModel Training, Action<Posterior> Finish)> prepare, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(workers);
        var gate = new Lock();
        var completed = 0;
        // Refits are long and differ in cost. Hand out one at a time, because a worker that takes several keeps the
        // later ones waiting while other workers are idle.
        var slots = Partitioner.Create(Enumerable.Range(0, attempts.Length), EnumerablePartitionerOptions.NoBuffering);
        Parallel.ForEach(slots, new ParallelOptions { MaxDegreeOfParallelism = workers }, (slot, loop) =>
        {
            if (cancellationToken.IsCancellationRequested)
            {
                loop.Stop();
                return;
            }

            var attempt = attempts[slot];
            Report(attempt, RefitStatus.Running);
            attempt.Execute(() =>
            {
                var (training, finish) = prepare(slot);
                var fit = attempt.CheckedFit(training, checks, cancellationToken);
                if (fit is null)
                {
                    return false;
                }

                Report(attempt, stage);
                cancellationToken.ThrowIfCancellationRequested();
                finish(fit);
                return true;
            }, cancellationToken);

            Report(attempt, attempt.Status, finished: true);
        });

        void Report(RefitJob attempt, RefitStatus status, bool finished = false)
        {
            if (progress is not null)
            {
                lock (gate)
                {
                    if (finished)
                    {
                        completed++;
                    }

                    progress(new RefitProgress(attempt, status, completed, attempts.Length));
                }
            }
        }
    }
}
