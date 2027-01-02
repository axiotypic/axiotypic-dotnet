// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    /// <summary>Fits once per excluded fold and scores each held-out unit jointly under that training fit.</summary>
    /// <remarks>
    /// A fold is a set of rows left out of one fit. A scoring unit is a set of rows predicted together.
    /// For example, to test prediction for a new student, keep all of that student's scores in one fold.
    /// Give them one unit key to score them jointly. A fold can contain several students.
    /// <para>
    /// Supply one scalar response and one fold key per row. By default each row is a scoring unit. To predict
    /// rows jointly, give them the same unit key and fold. Keys are ordered by first occurrence. The fit seed is
    /// options.Seed plus the zero-based fold position. Progress reports fold keys.
    /// </para>
    /// Automatic deletion requires one independent response with common inputs and fixed priors.
    /// Rebuild learned transforms on training rows. For a new participant use <see cref="ValidationSplit.PrepareJoint"/>
    /// to integrate a fresh effect across visits. Builders and scorers can run concurrently across folds.
    /// Cancellation returns completed work and identifies interrupted and unstarted folds. The workers limit is the
    /// most fits at the same time, and each fit runs its chains on one worker.
    /// </remarks>
    /// <exception cref="ArgumentException">The response, partition, worker count or a fit setting is invalid.</exception>
    /// <exception cref="InvalidOperationException">The response is unsupported or automatic deletion would be unsafe.</exception>
    /// <exception cref="OverflowException">The seed range or total score overflows.</exception>
    public CrossValidationReport CrossValidate(string name, ReadOnlySpan<int> folds, NutsOptions options,
        IReadOnlyList<int>? units = null, Func<ValidationSplit, ValidationModel>? rebuild = null, int workers = 1,
        SamplingCheckOptions? checks = null, Action<RefitProgress>? progress = null, CancellationToken cancellationToken = default) =>
        FitFolds(name, folds, options, HeldOutInputHandling.Refuse, units, rebuild, workers, checks, progress, cancellationToken);

    /// <summary>Fits this model once per excluded fold, with a choice for its priors and inputs, and scores each unit.</summary>
    /// <param name="name">The name of the observations.</param>
    /// <param name="folds">One key per row. Each fit leaves out the rows with one key.</param>
    /// <param name="options">
    /// The settings of each fit. Its seed is options.Seed plus the zero-based fold position. Use at least two chains, because a
    /// fit with one chain never passes its check.
    /// </param>
    /// <param name="inputs">What to do with the declared priors and inputs, which can have one value per row.</param>
    /// <param name="units">One key per row. Rows with the same key get one joint score. Omit it to score each row.</param>
    /// <param name="workers">The most fits at the same time. Each one runs its chains on one worker.</param>
    /// <param name="checks">Sampling limits, or null for the default limits.</param>
    /// <param name="progress">Optional synchronous reports, one at a time, on the threads that run the attempts. See <see cref="RefitProgress"/>.</param>
    /// <param name="cancellationToken">Stops the remaining work. The report has the completed work.</param>
    /// <returns>The attempts and scores. The report says if the fits kept the priors and inputs.</returns>
    /// <remarks>
    /// With <see cref="HeldOutInputHandling.KeepAsFitted"/> you need no function that builds the model again. This also accepts a
    /// <see cref="CustomDistribution"/>, a <see cref="CustomCountDistribution"/> and
    /// <see cref="ObserveLogLikelihoods"/>. The term of a row must use the response of that row only.
    /// <para>
    /// The score is fair only if no prior or input was calculated from the responses. The model cannot check this. For
    /// example, a predictor that holds the average response of each group carries the held-out responses into every fit,
    /// and the score is then too high.
    /// </para>
    /// <para>
    /// If you leave out all rows of a group, its effect has only its prior in that fit. The score then averages over the
    /// effects that a new group could have. A group whose effect has no prior stops the fit.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The response, partition, choice, worker count or a fit setting is invalid.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The model has a factor from <see cref="AddLogDensity"/>, a joint Gaussian process observation, more than one set of
    /// observations or several values per row. With <see cref="HeldOutInputHandling.Refuse"/>, an input has one value per row.
    /// </exception>
    /// <exception cref="OverflowException">The seed range or total score overflows.</exception>
#pragma warning disable RS0026 // The required choice separates the overloads. No call without it can select this one.
    [OverloadResolutionPriority(-1)] // A default argument by position keeps the meaning that it had before the choice.
    public CrossValidationReport CrossValidate(string name, ReadOnlySpan<int> folds, NutsOptions options, HeldOutInputHandling inputs,
        IReadOnlyList<int>? units = null, int workers = 1, SamplingCheckOptions? checks = null,
        Action<RefitProgress>? progress = null, CancellationToken cancellationToken = default)
#pragma warning restore RS0026
    {
        CheckChoice(inputs);
        return FitFolds(name, folds, options, inputs, units, null, workers, checks, progress, cancellationToken);
    }

    private CrossValidationReport FitFolds(string name, ReadOnlySpan<int> folds, NutsOptions options, HeldOutInputHandling inputs,
        IReadOnlyList<int>? units, Func<ValidationSplit, ValidationModel>? rebuild, int workers, SamplingCheckOptions? checks,
        Action<RefitProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Check(nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(workers);
        var target = ValidationTarget(name, inputs);

        if (folds.Length != target.Data!.Length)
        {
            throw new ArgumentException("Supply one fold per observation.", nameof(folds));
        }

        var assignments = folds.ToArray();
        var comparer = SeededEqualityComparer<int>.Instance;
        // Store only the exclusions. Materialize the complement inside each active worker.
        var rows = Enumerable.Range(0, assignments.Length).GroupBy(i => assignments[i], comparer).Select(g => g.ToArray()).ToArray();
        if (rows.Length < 2)
        {
            throw new ArgumentException("Supply at least two distinct folds.", nameof(folds));
        }

        if (units is not null && units.Count != folds.Length)
        {
            throw new ArgumentException("Supply one scoring unit per observation.", nameof(units));
        }

        rebuild ??= AutomaticRefit(target, inputs);

        // The held-out likelihood uses the compact row order within each fold.
        var positions = new int[assignments.Length];
        foreach (var fold in rows)
        {
            for (var i = 0; i < fold.Length; i++)
            {
                positions[fold[i]] = i;
            }
        }

        var pointwise = Enumerable.Range(0, assignments.Length).GroupBy(i => units?[i] ?? i, comparer).Select(group =>
        {
            var fold = assignments[group.First()];
            if (group.Any(i => assignments[i] != fold))
            {
                throw new ArgumentException("All rows in a scoring unit must belong to the same fold.", nameof(units));
            }

            return new ValidationUnit(group.Key, fold, group.ToArray(), target.Data!, positions, target.Ranges);
        }).ToArray();
        var byFold = pointwise.ToLookup(unit => unit.Fold, comparer);
        var jobs = new RefitJob[rows.Length];
        var attempts = new ValidationFold[rows.Length];
        for (var i = 0; i < rows.Length; i++)
        {
            var key = assignments[rows[i][0]];
            jobs[i] = new RefitJob(key, options, i);
            attempts[i] = new ValidationFold(jobs[i], byFold[key].ToArray());
        }

        var progressFailure = RefitJob.Run(jobs, workers, checks, progress, RefitStatus.Scoring, Prepare, cancellationToken);
        return new CrossValidationReport(attempts, pointwise, inputs == HeldOutInputHandling.KeepAsFitted)
        {
            ProgressFailure = progressFailure,
        };

        (CompiledModel, Action<Posterior>) Prepare(int slot)
        {
            var split = new ValidationSplit(target, jobs[slot].Key, rows[slot]);
            var model = rebuild(split);
            if (model?.Split != split)
            {
                throw new InvalidOperationException("Build the validation model from the supplied split.");
            }

            return (model.Training, Finish);

            void Finish(Posterior fit)
            {
                var heldOut = attempts[slot].Units;
                var scores = model.Score(fit, heldOut, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                for (var i = 0; i < heldOut.Count; i++)
                {
                    heldOut[i].Elpd = scores[i];
                }
            }
        }
    }

    private ScoringTarget ValidationTarget(string name, HeldOutInputHandling inputs = HeldOutInputHandling.Refuse)
    {
        var observed = _observations.FirstOrDefault(o => o.Name == name)
            ?? throw new ArgumentException("Supply a named observation.", nameof(name));
        if (inputs == HeldOutInputHandling.KeepAsFitted)
        {
            // A Gaussian process also fails the next check, which would not name it.
            RequireSeparateRows();
        }

        RequireScalarRows(observed);
        return ScoringTarget.For(observed) with { DensityId = _densityId };
    }

    private static void RequireScalarRows(ObservedFactor observed)
    {
        // A row of category counts has one likelihood term but several entries in the response array.
        if (observed.Terms.Process is not null || observed.Terms.Multivariate is not null ||
            observed.Data.Length != observed.Terms.Length)
        {
            throw new InvalidOperationException("Validation requires a scalar response per row.");
        }
    }
}
