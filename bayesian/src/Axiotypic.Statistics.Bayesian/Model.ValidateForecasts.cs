// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    /// <summary>Forecasts the next horizon rows from each of the last origins with a complete window.</summary>
    /// <remarks>
    /// Identify observations in time order, one scalar response per period. The first training history has
    /// row count minus horizon minus origins plus one rows. Each later history adds one row.
    /// For example, with ten observations, a horizon of two and three origins, the training sets contain
    /// the first six, seven and eight observations. Each fit predicts the next two observations. The forecast
    /// windows overlap, so the three scores can be dependent.
    /// Use the split's training rows for every fitted transformation. Pass only inputs known at the origin
    /// to the held-out law. The score integrates their joint likelihood over the training draws.
    /// The first origin uses a full fit. Unless refitEveryOrigin is true, later origins try a forward
    /// importance update from the latest checked fit. A failed weight check or an effective sample size
    /// below minimumEffectiveSampleSize triggers a full refit. Progress reports exclusive training cutoffs.
    /// Use at least two chains. A fit with one chain never passes its check, so every origin would run a full fit and fail.
    /// The seed reserved at each origin is options.Seed plus its zero-based position.
    /// Reports arrive on the calling thread, one at a time. There is one fit at a time, and it runs its chains on one
    /// worker. If the progress callback throws, the forecasts continue. See <see cref="RefitProgress"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">The name, schedule, sampler settings or weight limit is invalid.</exception>
    /// <exception cref="InvalidOperationException">
    /// The response is unsupported, keys are missing or automatic deletion is unsafe.
    /// </exception>
    /// <exception cref="OverflowException">The prediction count, stream schedule or total score overflows.</exception>
    public ForecastValidationReport ValidateForecasts(string name, int horizon, int origins, NutsOptions options,
        Func<ValidationSplit, ValidationModel>? rebuild = null, bool refitEveryOrigin = false,
        double minimumEffectiveSampleSize = 0, SamplingCheckOptions? checks = null,
        Action<RefitProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(origins);
        return RunForecasts(name, horizon, origins, [], options, rebuild, refitEveryOrigin, minimumEffectiveSampleSize,
            checks, progress, cancellationToken);
    }

    /// <summary>Forecasts the next horizon rows after each supplied training prefix.</summary>
    /// <remarks>
    /// Each cutoff is the number of rows known at the origin. Supply strictly increasing positive cutoffs
    /// with a complete window after each one. For example, 4 and 7 predict from rows 0 through 3 and
    /// 0 through 6 respectively. The report covers the data through the last forecast window.
    /// The schedule is copied before any callbacks. Each origin reserves options.Seed plus its position
    /// in the schedule. Appending later observations leaves these origins and streams unchanged.
    /// As in <see cref="ValidateForecasts"/>, learn transformations on the training rows only.
    /// A rejected importance update triggers a full refit. A failed rebuild or fit is recorded by origin.
    /// Reports arrive on the calling thread, one at a time. There is one fit at a time, and it runs its chains on one
    /// worker. If the progress callback throws, the forecasts continue. See <see cref="RefitProgress"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">The name, cutoffs, horizon, sampler settings or weight limit is invalid.</exception>
    /// <exception cref="InvalidOperationException">
    /// The response is unsupported, keys are missing or automatic deletion is unsafe.
    /// </exception>
    /// <exception cref="OverflowException">The prediction count, stream schedule or total score overflows.</exception>
    public ForecastValidationReport ValidateForecastsAt(string name, int horizon, ReadOnlySpan<int> trainingCutoffs,
        NutsOptions options, Func<ValidationSplit, ValidationModel>? rebuild = null, bool refitEveryOrigin = false,
        double minimumEffectiveSampleSize = 0, SamplingCheckOptions? checks = null,
        Action<RefitProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        if (trainingCutoffs.IsEmpty)
        {
            throw new ArgumentException("Supply at least one training cutoff.", nameof(trainingCutoffs));
        }

        return RunForecasts(name, horizon, trainingCutoffs.Length, trainingCutoffs, options, rebuild, refitEveryOrigin,
            minimumEffectiveSampleSize, checks, progress, cancellationToken);
    }

    private ForecastValidationReport RunForecasts(string name, int horizon, int origins, ReadOnlySpan<int> trainingCutoffs,
        NutsOptions options, Func<ValidationSplit, ValidationModel>? rebuild, bool refitEveryOrigin,
        double minimumEffectiveSampleSize, SamplingCheckOptions? checks,
        Action<RefitProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Check(nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(horizon);
        if (!double.IsFinite(minimumEffectiveSampleSize) || minimumEffectiveSampleSize < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(minimumEffectiveSampleSize));
        }

        var target = ValidationTarget(name);
        var identity = target.Identity ?? throw new InvalidOperationException(
            "Use IdentifyObservations to declare time keys and what is known at each forecast origin.");
        var last = identity.RowKeys.Count - horizon;
        if (trainingCutoffs.IsEmpty && origins > last)
        {
            throw new ArgumentException("Every origin needs at least one training row and a complete forecast window.", nameof(origins));
        }

        var prior = 0;
        foreach (var cutoff in trainingCutoffs)
        {
            if (cutoff <= prior || cutoff > last)
            {
                throw new ArgumentException("Use increasing positive cutoffs with a complete window after each one.", nameof(trainingCutoffs));
            }

            prior = cutoff;
        }

        if ((long)horizon * origins > Array.MaxLength)
        {
            throw new OverflowException("The forecast schedule needs too many predictions.");
        }

        rebuild ??= AutomaticRefit(target, HeldOutInputHandling.Refuse);
        var first = last - origins + 1;
        var jobs = new RefitJob[origins];
        var attempts = new ForecastAttempt[origins];
        for (var i = 0; i < origins; i++)
        {
            var cutoff = trainingCutoffs.IsEmpty ? first + i : trainingCutoffs[i];
            jobs[i] = new RefitJob(cutoff, options, i);
            attempts[i] = new ForecastAttempt(jobs[i], identity, horizon);
        }

        // Only a successful full fit can supply draws to a later origin. Never chain smoothed weights.
        (CompiledModel Model, Posterior Draws, string Origin)? previous = null;
        var reporter = new RefitReporter(progress, origins, cancellationToken);
        for (var i = 0; i < origins && !cancellationToken.IsCancellationRequested; i++)
        {
            var slot = i;
            var job = jobs[slot];
            reporter.Report(job, RefitStatus.Running);
            job.Execute(() => Forecast(slot), cancellationToken);
            reporter.Report(job, job.Status, finished: true);
        }

        return new ForecastValidationReport(target, horizon, attempts) { ProgressFailure = reporter.Failure };

        bool Forecast(int slot)
        {
            var job = jobs[slot];
            var attempt = attempts[slot];
            var split = new ValidationSplit(target, job.Key, horizon);
            var model = rebuild(split);
            if (model?.Split != split || model.HeldOut is null)
            {
                throw new InvalidOperationException("Use Prepare on the supplied split with training and future laws.");
            }

            if (!refitEveryOrigin && previous is { } source)
            {
                attempt.SourceOrigin = source.Origin;
                var weights = source.Model.ForecastWeights(model.Training, source.Draws, cancellationToken);
                attempt.Weights = weights?.Check;
                if (weights is null)
                {
                    attempt.RefitReason = "The parameter coordinates changed or the density ratio was non-finite.";
                }
                else if (!weights.Check.Passed)
                {
                    attempt.RefitReason = "The importance ratios failed the Pareto tail check.";
                }
                else if (weights.Check.EffectiveSampleSize < minimumEffectiveSampleSize)
                {
                    attempt.RefitReason = "The effective sample size of the weights was below the requested minimum.";
                }
                else
                {
                    Score(source.Model, source.Draws, weights.Normalized);
                    return true;
                }
            }

            var fit = job.CheckedFit(model.Training, checks, cancellationToken);
            if (fit is null)
            {
                return false;
            }

            Score(model.Training, fit, null);
            previous = (model.Training, fit, attempt.Origin);
            return true;

            void Score(CompiledModel training, Posterior draws, double[]? weights)
            {
                reporter.Report(job, RefitStatus.Scoring);
                cancellationToken.ThrowIfCancellationRequested();
                var result = training.ScoreForecast(draws, model, weights, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                attempt.Predictions = result.Predictions;
                attempt.Elpd = result.Score;
            }
        }
    }
}
