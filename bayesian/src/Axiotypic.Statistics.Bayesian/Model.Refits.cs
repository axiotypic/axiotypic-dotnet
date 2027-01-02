// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    // These are the actual factors on the sampler's coordinate scale, including Jacobians.
    // ParameterPrior.Density is on the reported scale and cannot replace them.
    private Expr? _priorTarget;

    /// <summary>Starts an empty model.</summary>
    public Model() { }

    private Model(Model source, bool priorsOnly)
    {
        _owner = source._owner;
        _count = source._count;
        _parameters.AddRange(source._parameters);
        _priors.AddRange(source._priors);
        _outputs.AddRange(source._outputs);
        _names.UnionWith(source._names);
        _priorTarget = source._priorTarget;
        _inputChecks.AddRange(source._inputChecks);
        if (priorsOnly)
        {
            _target = _priorTarget;
            _names.Remove(source._observations[0].Name);
        }
        else
        {
            _hasCustomDensity = source._hasCustomDensity;
            _target = source._target;
            _observations.AddRange(source._observations);
            _outcomes.AddRange(source._outcomes);
        }
    }

    private void AddPrior(Expr factor)
    {
        var onlyPriors = _target == _priorTarget;
        AddFactor(factor);
        _priorTarget = onlyPriors ? _target : _priorTarget is null ? factor : _priorTarget + factor;
    }

    internal Model CopyForRefit() => new(this, priorsOnly: false);
    internal ObservedFactor LastObservation => _observations[^1];
    internal Expr? LastOutcomeMean => _outcomes[^1].Mean;

    // Adds some rows of a response that another copy of this model observed.
    internal void ObserveRows(ObservedFactor observed, OutcomeSpec outcome, int[] rows)
    {
        Reserve(observed.Name);
        var terms = SelectedRows.Take(observed.Terms, rows);
        var data = SelectedRows.Take(observed.Data, rows);
        // If every count is exact, a model of these rows has no upper limits.
        var upper = observed.UpperCounts is null ? null : SelectedRows.Take(observed.UpperCounts, rows);
        // The same holds for measurements. Truncation can have its own limits for each row.
        var ranges = observed.Ranges is null ? null : SelectedRows.Take(observed.Ranges, rows);
        var isExact = ranges is null || Array.TrueForAll(ranges, range => range.Lower == range.Upper);
        var truncated = (observed.Continuous as Truncated)?.Select(rows);
        _outcomes.Add(outcome.ForRows(rows));
        _observations.Add(observed with
        {
            Distribution = truncated?.Name ?? observed.Distribution,
            Kind = isExact && observed.Kind == LikelihoodKind.Censored ? LikelihoodKind.Density : observed.Kind,
            Terms = terms,
            Data = data,
            Trials = observed.Trials is null ? null : SelectedRows.Take(observed.Trials, rows),
            UpperCounts = upper is null || upper.Select(count => (double)count).SequenceEqual(data) ? null : upper,
            Continuous = truncated ?? observed.Continuous,
            Ranges = isExact ? null : ranges,
            Target = null,
        });
        AddFactor(Functions.Sum(terms));
    }

    // The held-out rows can be the only ones that depend on a parameter without a prior. Nothing would then limit its
    // draws.
    // CheckFreeVectors finds this only for a vector, and only if the density looks up its elements directly.
    internal void CheckFreeParameters()
    {
        if (!_priors.Contains(default))
        {
            return;
        }

        var target = _target!.Unnamed;
        var users = ElementDependencies.Users(CompiledModel.Order([target]), target, [0], skipsFlatUses: true)
            .Where(pair => pair.Key.Operation == Operation.Parameter).ToDictionary(pair => pair.Key.Offset, pair => pair.Value);
        for (var i = 0; i < _parameters.Count; i++)
        {
            var parameter = _parameters[i];
            if (_priors[i] != default)
            {
                continue;
            }

            var unused = users.TryGetValue(parameter.Offset, out var used)
                ? Array.IndexOf(used, ElementDependencies.None) : 0;
            if (unused >= 0)
            {
                var name = parameter.Dimension is null ? parameter.Name : $"{parameter.Name}[{unused}]";
                throw new InvalidOperationException($"The training rows leave '{name}' unused, and it has no prior. " +
                    "Give it a prior, or keep a row that uses it in training.");
            }
        }
    }

    /// <summary>Rebuilds a model without one row or group, including an unflagged unit, using its original key.</summary>
    /// <remarks>
    /// Automatic deletion requires one independent scalar response with common distribution inputs and fixed priors.
    /// For a learned transformation, use <see cref="PredictiveScore.LeaveOut"/> and rebuild it on the training rows.
    /// </remarks>
    /// <exception cref="ArgumentException">The score belongs to a different model or the key is unknown.</exception>
    /// <exception cref="InvalidOperationException">The score or model does not support automatic deletion.</exception>
    public RefitModel LeaveOut(PredictiveScore score, int unit) => LeaveOut(score, unit, HeldOutInputHandling.Refuse);

    /// <summary>Rebuilds a model without one row or group, with a choice for its priors and inputs.</summary>
    /// <param name="score">The LOO score of the full fit of this model.</param>
    /// <param name="unit">The original key of the row or group.</param>
    /// <param name="inputs">What to do with the declared priors and inputs, which can have one value per row.</param>
    /// <remarks>
    /// It is fair to keep the priors and inputs only if none was calculated from the responses. See
    /// <see cref="HeldOutInputHandling.KeepAsFitted"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The score belongs to a different model, or the key or the choice is unknown.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The score or model does not support automatic deletion, or only the held-out rows use a parameter without a prior.
    /// </exception>
    public RefitModel LeaveOut(PredictiveScore score, int unit, HeldOutInputHandling inputs)
    {
        ArgumentNullException.ThrowIfNull(score);
        var prepare = AutomaticLeaveOut(score.Target, inputs);
        return prepare(score.LeaveOut(unit));
    }

    /// <summary>Builds the automatic refit for a selected split with fixed, common distribution inputs.</summary>
    /// <remarks>Pass this method as the builder for <see cref="PredictiveScore.Influence"/>.</remarks>
    /// <exception cref="ArgumentException">The split belongs to a different model.</exception>
    /// <exception cref="InvalidOperationException">Automatic deletion would be unsafe.</exception>
    public RefitModel LeaveOut(RefitSplit split) => LeaveOut(split, HeldOutInputHandling.Refuse);

    /// <summary>Builds the refit for a selected split, with a choice for the priors and inputs.</summary>
    /// <param name="split">The rows to leave out.</param>
    /// <param name="inputs">What to do with the declared priors and inputs, which can have one value per row.</param>
    /// <remarks>
    /// Call this method in the builder for <see cref="PredictiveScore.Influence"/>.
    /// It is fair to keep the priors and inputs only if none was calculated from the responses. See
    /// <see cref="HeldOutInputHandling.KeepAsFitted"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">The split belongs to a different model, or the choice is unknown.</exception>
    /// <exception cref="InvalidOperationException">
    /// Automatic deletion would be unsafe, or only the held-out rows use a parameter without a prior.
    /// </exception>
    public RefitModel LeaveOut(RefitSplit split, HeldOutInputHandling inputs)
    {
        ArgumentNullException.ThrowIfNull(split);
        return AutomaticLeaveOut(split.Target, inputs)(split);
    }

    /// <summary>Refits each warned LOO unit with common distribution inputs. Each fit uses one worker.</summary>
    /// <remarks>
    /// The seed is options.Seed plus the zero-based score position. Progress reports the original keys.
    /// Cancellation returns the completed work and identifies interrupted and unstarted units.
    /// Use <see cref="PredictiveScore.RefitFlagged"/> when training must learn a transformation.
    /// </remarks>
    /// <exception cref="ArgumentException">The score, worker count, a fit setting or a stream is invalid.</exception>
    /// <exception cref="InvalidOperationException">Automatic deletion would be unsafe.</exception>
    /// <exception cref="OverflowException">The schedule or aggregate score overflows.</exception>
    public RefitReport RefitFlagged(PredictiveScore score, NutsOptions options, int workers = 1,
        SamplingCheckOptions? checks = null, Action<RefitProgress>? progress = null, CancellationToken cancellationToken = default) =>
        RefitFlagged(score, options, HeldOutInputHandling.Refuse, workers, checks, progress, cancellationToken);

    /// <summary>Refits each warned LOO unit, with a choice for the priors and inputs. Each fit uses one worker.</summary>
    /// <param name="score">The LOO score of the full fit of this model.</param>
    /// <param name="options">
    /// The settings of each fit. Its seed is options.Seed plus the zero-based score position. Use at least two chains, because a
    /// fit with one chain never passes its check.
    /// </param>
    /// <param name="inputs">What to do with the declared priors and inputs, which can have one value per row.</param>
    /// <param name="workers">The most refits at the same time. Each one runs its chains on one worker.</param>
    /// <param name="checks">Sampling limits, or null for the default limits.</param>
    /// <param name="progress">Optional synchronous reports, one at a time, on the threads that run the attempts. See <see cref="RefitProgress"/>.</param>
    /// <param name="cancellationToken">Stops the remaining work. The report has the completed work.</param>
    /// <remarks>
    /// A fit fails if only its held-out rows use a parameter without a prior. The report keeps the error and the other fits.
    /// It is fair to keep the priors and inputs only if none was calculated from the responses. See
    /// <see cref="HeldOutInputHandling.KeepAsFitted"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The score, choice, worker count, a fit setting or a stream is invalid.
    /// </exception>
    /// <exception cref="InvalidOperationException">Automatic deletion would be unsafe.</exception>
    /// <exception cref="OverflowException">The schedule or aggregate score overflows.</exception>
#pragma warning disable RS0026 // The required choice separates the overloads. No call without it can select this one.
    [OverloadResolutionPriority(-1)] // A default argument by position keeps the meaning that it had before the choice.
    public RefitReport RefitFlagged(PredictiveScore score, NutsOptions options, HeldOutInputHandling inputs, int workers = 1,
        SamplingCheckOptions? checks = null, Action<RefitProgress>? progress = null, CancellationToken cancellationToken = default)
#pragma warning restore RS0026
    {
        ArgumentNullException.ThrowIfNull(score);
        var prepare = AutomaticLeaveOut(score.Target, inputs);
        return score.RefitFlagged(options, prepare, workers, checks, progress, cancellationToken);
    }

    private Func<RefitSplit, RefitModel> AutomaticLeaveOut(ScoringTarget target, HeldOutInputHandling inputs)
    {
        var prepare = AutomaticRefit(target, inputs);
        return split => new RefitModel(split, prepare(split.Rows));
    }

    private static void CheckChoice(HeldOutInputHandling inputs)
    {
        if (inputs is not (HeldOutInputHandling.Refuse or HeldOutInputHandling.KeepAsFitted))
        {
            throw new ArgumentOutOfRangeException(nameof(inputs));
        }
    }

    // Something other than the terms of the rows could hold a held-out response.
    private void RequireSeparateRows()
    {
        if (_hasCustomDensity)
        {
            throw new InvalidOperationException("AddLogDensity can depend on the omitted response. Rebuild the training factors explicitly.");
        }

        if (_observations.Count != 1)
        {
            throw new InvalidOperationException("Automatic deletion requires one observation factor. Another factor could use the same response.");
        }

        if (_observations[0].Terms.Process is not null)
        {
            throw new InvalidOperationException("A joint Gaussian process observation cannot be deleted one row at a time.");
        }
    }

    private Func<ValidationSplit, ValidationModel> AutomaticRefit(ScoringTarget target, HeldOutInputHandling choice)
    {
        CheckChoice(choice);
        RequireSeparateRows();
        var observed = _observations[0];
        if (target.DensityId != _densityId || target.Name != observed.Name)
        {
            throw new ArgumentException("Supply a native score from this fitted model and observation.", nameof(target));
        }

        var outcome = _outcomes.Single(row => row.Name == observed.Name);
        if (choice == HeldOutInputHandling.KeepAsFitted)
        {
            RequireScalarRows(observed);
            var priors = new Model(this, priorsOnly: true);
            return split => split.KeepInputs(priors, observed, outcome);
        }

        var inputs = outcome.Distribution?.Inputs ?? outcome.Successes?.Inputs ?? outcome.Counts?.Inputs
            ?? (outcome.Trials is null ? outcome.Categorical?.Inputs : null);
        if (inputs is null || outcome.Distribution is CustomDistribution || outcome.Counts is CustomCountDistribution ||
            CompiledModel.Order(inputs).Any(node => node.Length != 1 || node.Operation == Operation.Custom))
        {
            throw new InvalidOperationException("Rebuild row-dependent inputs, learned transforms and custom likelihoods on training rows explicitly.");
        }

        var model = new Model(this, priorsOnly: true);
        return split => outcome.Distribution is { } continuous ? split.Prepare(model, split.TrainingLaw(continuous), split.HeldOutLaw(continuous))
            : outcome.Successes is { } successes ? split.Prepare(model, successes, successes)
            : outcome.Categorical is { } categorical ? split.Prepare(model, categorical, categorical)
            : split.Prepare(model, outcome.Counts!, outcome.Counts!);
    }
}
