// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
    /// Cancellation returns completed work and identifies interrupted and unstarted folds.
    /// </remarks>
    /// <exception cref="ArgumentException">The response, partition, worker count or a fit setting is invalid.</exception>
    /// <exception cref="InvalidOperationException">The response is unsupported or automatic deletion would be unsafe.</exception>
    /// <exception cref="OverflowException">The seed range or total score overflows.</exception>
    public CrossValidationReport CrossValidate(string name, ReadOnlySpan<int> folds, NutsOptions options,
        IReadOnlyList<int>? units = null, Func<ValidationSplit, ValidationModel>? rebuild = null, int workers = 1,
        SamplingCheckOptions? checks = null, Action<RefitProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Check(nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(workers);
        var target = ValidationTarget(name);

        if (folds.Length != target.Data!.Length)
        {
            throw new ArgumentException("Supply one fold per observation.", nameof(folds));
        }

        var assignments = folds.ToArray();
        // Store only the exclusions. Materialize the complement inside each active worker.
        var rows = Enumerable.Range(0, assignments.Length).GroupBy(i => assignments[i]).Select(g => g.ToArray()).ToArray();
        if (rows.Length < 2)
        {
            throw new ArgumentException("Supply at least two distinct folds.", nameof(folds));
        }

        if (units is not null && units.Count != folds.Length)
        {
            throw new ArgumentException("Supply one scoring unit per observation.", nameof(units));
        }

        rebuild ??= AutomaticRefit(target);

        // The held-out likelihood uses the compact row order within each fold.
        var positions = new int[assignments.Length];
        foreach (var fold in rows)
        {
            for (var i = 0; i < fold.Length; i++)
            {
                positions[fold[i]] = i;
            }
        }

        var pointwise = Enumerable.Range(0, assignments.Length).GroupBy(i => units?[i] ?? i).Select(group =>
        {
            var fold = assignments[group.First()];
            if (group.Any(i => assignments[i] != fold))
            {
                throw new ArgumentException("All rows in a scoring unit must belong to the same fold.", nameof(units));
            }

            return new ValidationUnit(group.Key, fold, group.ToArray(), target.Data!, positions, target.Ranges);
        }).ToArray();
        var byFold = pointwise.ToLookup(unit => unit.Fold);
        var jobs = new RefitJob[rows.Length];
        var attempts = new ValidationFold[rows.Length];
        for (var i = 0; i < rows.Length; i++)
        {
            var key = assignments[rows[i][0]];
            jobs[i] = new RefitJob(key, options, i);
            attempts[i] = new ValidationFold(jobs[i], byFold[key].ToArray());
        }

        RefitJob.Run(jobs, workers, checks, progress, RefitStatus.Scoring, Prepare, cancellationToken);
        return new CrossValidationReport(attempts, pointwise);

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

    private ScoringTarget ValidationTarget(string name)
    {
        var observed = _observations.FirstOrDefault(o => o.Name == name)
            ?? throw new ArgumentException("Supply a named observation.", nameof(name));
        // A row of category counts has one likelihood term but several entries in the response array.
        if (observed.Terms.Process is not null || observed.Terms.Multivariate is not null ||
            observed.Data.Length != observed.Terms.Length)
        {
            throw new InvalidOperationException("Validation requires a scalar response per row.");
        }

        return new ScoringTarget(name, observed.Kind, observed.Data, observed.Trials, null,
            observed.UpperCounts, Identity: observed.Target, Ranges: observed.Ranges, Selection: observed.Selection)
        {
            DensityId = _densityId,
        };
    }
}
