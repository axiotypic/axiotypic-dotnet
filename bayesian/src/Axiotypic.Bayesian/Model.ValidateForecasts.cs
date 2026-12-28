// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

public sealed partial class Model
{
    /// <summary>Forecasts the next horizon rows from each of the last origins with a complete window.</summary>
    /// <remarks>
    /// Identify observations in time order, one per period. The first training history has
    /// row count minus horizon minus origins plus one rows. Each later history adds one row.
    /// Use the split's training rows for every fitted transformation. Pass only inputs known at the origin
    /// to the held-out law. The score integrates their joint likelihood over the training draws.
    /// The first origin uses a full fit. Unless refitEveryOrigin is true, later origins try a forward
    /// importance update from the latest checked fit. A failed weight check or an effective sample size
    /// below minimumEffectiveSampleSize triggers a full refit. Progress reports exclusive training cutoffs.
    /// The seed reserved at each origin is options.Seed plus its zero-based position.
    /// </remarks>
    /// <exception cref="ArgumentException">The name, schedule, sampler settings or weight limit is invalid.</exception>
    /// <exception cref="InvalidOperationException">Observation keys are missing or automatic deletion is unsafe.</exception>
    /// <exception cref="OverflowException">The prediction count, stream schedule or total score overflows.</exception>
    public ForecastValidationReport ValidateForecasts(string name, int horizon, int origins, NutsOptions options,
        Func<ValidationSplit, ValidationModel>? rebuild = null, bool refitEveryOrigin = false,
        double minimumEffectiveSampleSize = 0, SamplingCheckOptions? checks = null,
        Action<RefitProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.Chains);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(horizon);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(origins);
        if (!double.IsFinite(minimumEffectiveSampleSize) || minimumEffectiveSampleSize < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(minimumEffectiveSampleSize));
        }

        var target = ValidationTarget(name);
        var identity = target.Identity ?? throw new InvalidOperationException(
            "Use IdentifyObservations to declare time keys and what is known at each forecast origin.");
        if ((long)horizon + origins > identity.RowKeys.Count)
        {
            throw new ArgumentException("Every origin needs at least one training row and a complete forecast window.", nameof(origins));
        }

        if ((long)horizon * origins > Array.MaxLength)
        {
            throw new OverflowException("The forecast schedule needs too many predictions.");
        }

        rebuild ??= AutomaticRefit(target);
        var first = identity.RowKeys.Count - horizon - origins + 1;
        var jobs = new RefitJob[origins];
        var attempts = new ForecastAttempt[origins];
        for (var i = 0; i < origins; i++)
        {
            jobs[i] = new RefitJob(first + i, options, i);
            attempts[i] = new ForecastAttempt(jobs[i], identity, horizon);
        }

        // Only a successful full fit can supply draws to a later origin. Never chain smoothed weights.
        (CompiledModel Model, Posterior Draws, string Origin)? previous = null;
        for (var i = 0; i < origins && !cancellationToken.IsCancellationRequested; i++)
        {
            var slot = i;
            var job = jobs[slot];
            progress?.Invoke(new RefitProgress(job, RefitStatus.Running, slot, origins));
            job.Execute(() => Forecast(slot), cancellationToken);
            progress?.Invoke(new RefitProgress(job, job.Status, slot + 1, origins));
        }

        return new ForecastValidationReport(target, horizon, attempts);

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
                progress?.Invoke(new RefitProgress(job, RefitStatus.Scoring, slot, origins));
                cancellationToken.ThrowIfCancellationRequested();
                var result = training.ScoreForecast(draws, model, weights, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                attempt.Predictions = result.Predictions;
                attempt.Elpd = result.Score;
            }
        }
    }
}
