// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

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
    /// <param name="options">
    /// Fit settings. Each seed is the supplied seed plus the unit's original zero-based position. Use at least two chains,
    /// because a fit with one chain never passes its check.
    /// </param>
    /// <param name="rebuild">
    /// Builds a fresh model for the supplied split. Use only training rows for learned transformations and other
    /// likelihood factors. With multiple workers the function must support concurrent calls. A failure is recorded once.
    /// </param>
    /// <param name="workers">Maximum simultaneous refits. Each fit runs its chains on one worker.</param>
    /// <param name="checks">Sampling limits, or null for the default limits.</param>
    /// <param name="progress">Optional synchronous reports, one at a time, on the threads that run the attempts. See <see cref="RefitProgress"/>.</param>
    /// <param name="cancellationToken">Stops scheduling and interrupts fitting and scoring. Returns the partial report.</param>
    /// <exception cref="ArgumentException">The worker count or a fit setting is invalid, or a seed repeats the original fit.</exception>
    /// <exception cref="InvalidOperationException">The score lacks scalar LOO rows or training data.</exception>
    /// <exception cref="OverflowException">The seed schedule or aggregate score overflows.</exception>
    public RefitReport RefitFlagged(NutsOptions options, Func<RefitSplit, RefitModel> rebuild, int workers = 1,
        SamplingCheckOptions? checks = null, Action<RefitProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        RequireRows();
        var indices = Enumerable.Range(0, Pointwise.Count).Where(i => Pointwise[i].HasWarning).ToArray();
        var (attempts, progressFailure) = RunRefits(indices, options, rebuild, workers, checks, progress, cancellationToken);
        return new RefitReport(this, attempts) { ProgressFailure = progressFailure };
    }

    private (RefitAttempt[] Attempts, Exception? ProgressFailure) RunRefits(int[] indices, NutsOptions options,
        Func<RefitSplit, RefitModel> rebuild, int workers, SamplingCheckOptions? checks, Action<RefitProgress>? progress,
        CancellationToken cancellationToken, Func<Posterior, ElementSummary>? estimate = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(rebuild);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(workers);
        options.Check(nameof(options));
        var attempts = new RefitAttempt[indices.Length];
        var jobs = new RefitJob[indices.Length];
        for (var slot = 0; slot < attempts.Length; slot++)
        {
            var index = indices[slot];
            var original = Pointwise[index];
            jobs[slot] = new RefitJob(original.Unit, options, index, Target.FitSeed);
            attempts[slot] = new RefitAttempt(original, jobs[slot]);
        }

        var progressFailure = RefitJob.Run(jobs, workers, checks, progress,
            estimate is null ? RefitStatus.Scoring : RefitStatus.Estimating, Prepare, cancellationToken);
        return (attempts, progressFailure);

        (CompiledModel, Action<Posterior>) Prepare(int slot)
        {
            var split = new RefitSplit(this, indices[slot]);
            var model = rebuild(split);
            if (model?.Split != split)
            {
                throw new InvalidOperationException("Build the refit from the supplied split.");
            }

            attempts[slot].KeepsInputs = model.KeepsInputs;
            return (model.Training, Finish);

            void Finish(Posterior fit)
            {
                if (estimate is null)
                {
                    var score = model.LogPredictiveDensity(fit, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    attempts[slot].Elpd = score;
                }
                else
                {
                    var summary = estimate(fit);
                    cancellationToken.ThrowIfCancellationRequested();
                    attempts[slot].Estimate = summary;
                }
            }
        }
    }
}
