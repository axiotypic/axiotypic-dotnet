// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

public sealed partial class PredictiveScore
{
    /// <summary>Partitions rows by the original LOO key, whether or not the unit has a warning.</summary>
    /// <exception cref="ArgumentException">The unit key is unknown.</exception>
    /// <exception cref="InvalidOperationException">This is not a LOO score with scalar observation rows and training data.</exception>
    public RefitSplit LeaveOut(int unit)
    {
        RequireRows();
        for (var i = 0; i < Pointwise.Count; i++)
        {
            if (Pointwise[i].Unit == unit)
            {
                return new RefitSplit(this, i);
            }
        }

        throw new ArgumentException($"Unknown held-out unit {unit}.", nameof(unit));
    }

    private void RequireRows()
    {
        if (Criterion != PredictiveCriterion.PsisLoo)
        {
            throw new InvalidOperationException("Only LOO scores support refitting.");
        }

        if (Target.Data is null)
        {
            throw new InvalidOperationException("TrainingDataRequired. Use the original observations before saving.");
        }

        if (Target.Columns != 1 || Target.Data.Length != (Target.Groups?.Length ?? Pointwise.Count))
        {
            throw new InvalidOperationException("Refitting requires one scalar observation per row.");
        }

        if (Pointwise.Count < 2)
        {
            throw new InvalidOperationException("Deleting this unit would leave no training rows.");
        }
    }

    /// <summary>Rebuilds and checks one training fit per warned LOO unit and replaces only successful scores.</summary>
    /// <param name="options">Fit settings. Each seed is the supplied seed plus the unit's original zero-based position.</param>
    /// <param name="rebuild">
    /// Builds a fresh model for the supplied split. Use only training rows for learned transformations and other
    /// likelihood factors. With multiple workers the function must support concurrent calls. A failure is recorded once.
    /// </param>
    /// <param name="workers">Maximum simultaneous refits. Each fit runs its chains on one worker.</param>
    /// <param name="checks">Sampling limits, or null for the default limits.</param>
    /// <param name="progress">Optional synchronous, serialized reports from worker threads. The callback must not throw.</param>
    /// <param name="cancellationToken">Stops scheduling and interrupts fitting and scoring. Returns the partial report.</param>
    /// <exception cref="ArgumentException">A worker or chain count is invalid, or a seed repeats the original fit.</exception>
    /// <exception cref="InvalidOperationException">The score lacks scalar LOO rows or training data.</exception>
    /// <exception cref="OverflowException">The seed schedule or aggregate score overflows.</exception>
    public RefitReport RefitFlagged(NutsOptions options, Func<RefitSplit, RefitModel> rebuild, int workers = 1,
        SamplingCheckOptions? checks = null, Action<RefitProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        RequireRows();
        var indices = Enumerable.Range(0, Pointwise.Count).Where(i => Pointwise[i].HasWarning).ToArray();
        return new RefitReport(this, RunRefits(indices, options, rebuild, workers, checks, progress, cancellationToken));
    }

    private RefitAttempt[] RunRefits(int[] indices, NutsOptions options, Func<RefitSplit, RefitModel> rebuild, int workers,
        SamplingCheckOptions? checks, Action<RefitProgress>? progress, CancellationToken cancellationToken,
        Func<Posterior, ElementSummary>? estimate = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(rebuild);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(workers);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.Chains);
        var attempts = new RefitAttempt[indices.Length];
        for (var slot = 0; slot < attempts.Length; slot++)
        {
            var index = indices[slot];
            var seed = checked(options.Seed + (ulong)index);
            if (seed == Target.FitSeed)
            {
                throw new ArgumentException("The refit streams overlap the original fit. Choose a different seed range.", nameof(options));
            }

            attempts[slot] = new RefitAttempt(Pointwise[index], options with { Seed = seed, MaxDegreeOfParallelism = 1 });
        }

        var gate = new Lock();
        var completed = 0;
        Parallel.For(0, attempts.Length, new ParallelOptions { MaxDegreeOfParallelism = workers }, (slot, loop) =>
        {
            if (cancellationToken.IsCancellationRequested)
            {
                loop.Stop();
                return;
            }

            var attempt = attempts[slot];
            Report(attempt, RefitStatus.Running);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var split = new RefitSplit(this, indices[slot]);
                var model = rebuild(split);
                if (model?.Split != split)
                {
                    throw new InvalidOperationException("Build the refit from the supplied split.");
                }

                cancellationToken.ThrowIfCancellationRequested();
                var fit = model.Training.Sample(attempt.Options, cancellationToken: cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                attempt.Check = fit.CheckSampling(checks);
                cancellationToken.ThrowIfCancellationRequested();
                if (!attempt.Check.Passed)
                {
                    attempt.Status = RefitStatus.CheckFailed;
                }
                else if (estimate is null)
                {
                    Report(attempt, RefitStatus.Scoring);
                    var score = model.LogPredictiveDensity(fit, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    attempt.Elpd = score;
                    attempt.Status = RefitStatus.Succeeded;
                }
                else
                {
                    Report(attempt, RefitStatus.Estimating);
                    cancellationToken.ThrowIfCancellationRequested();
                    var summary = estimate(fit);
                    cancellationToken.ThrowIfCancellationRequested();
                    attempt.Estimate = summary;
                    attempt.Status = RefitStatus.Succeeded;
                }
            }
            catch (OperationCanceledException error) when (cancellationToken.IsCancellationRequested)
            {
                attempt.Status = RefitStatus.Canceled;
                attempt.Failure = error;
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                // An arbitrary caller-supplied rebuild can fail. Preserve the error and the other units' results.
                attempt.Status = RefitStatus.Failed;
                attempt.Failure = error;
            }

            Report(attempt, attempt.Status, finished: true);
        });

        return attempts;

        void Report(RefitAttempt attempt, RefitStatus status, bool finished = false)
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
