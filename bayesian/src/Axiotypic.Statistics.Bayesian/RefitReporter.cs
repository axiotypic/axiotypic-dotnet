// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

// Sends the progress of one batch to the caller. An exception from the callback must not reach the refit that called it,
// because it says nothing about the model.
internal sealed class RefitReporter(Action<RefitProgress>? callback, int scheduled, CancellationToken cancellationToken)
{
    private readonly Lock _gate = new();
    private int _completed;

    /// <summary>Gets what the callback threw, or null. Read it after the workers stop.</summary>
    internal Exception? Failure { get; private set; }

    internal void Report(RefitJob job, RefitStatus status, bool finished = false)
    {
        if (callback is null)
        {
            return;
        }

        lock (_gate)
        {
            // The callback can have left its own state half changed, so do not call it again.
            if (Failure is not null)
            {
                return;
            }

            if (finished)
            {
                _completed++;
            }

            try
            {
                callback(new RefitProgress(job, status, _completed, scheduled));
            }
            catch (OperationCanceledException error) when (cancellationToken.IsCancellationRequested
                && error.CancellationToken == cancellationToken)
            {
                // The callback checked the caller's token. The refit checks it too. Another token, such as that of a
                // display, says nothing about the refits.
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                Failure = error;
            }
        }
    }
}
