// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
        _scaleChecks.AddRange(source._scaleChecks);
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

    /// <summary>Rebuilds a model without one row or group, including an unflagged unit, using its original key.</summary>
    /// <remarks>
    /// Automatic deletion requires one independent scalar response with common distribution inputs and fixed priors.
    /// For a learned transformation, use <see cref="PredictiveScore.LeaveOut"/> and rebuild it on the training rows.
    /// </remarks>
    /// <exception cref="ArgumentException">The score belongs to a different model or the key is unknown.</exception>
    /// <exception cref="InvalidOperationException">The score or model does not support automatic deletion.</exception>
    public RefitModel LeaveOut(PredictiveScore score, int unit)
    {
        ArgumentNullException.ThrowIfNull(score);
        var prepare = AutomaticLeaveOut(score.Target);
        return prepare(score.LeaveOut(unit));
    }

    /// <summary>Builds the automatic refit for a selected split with fixed, common distribution inputs.</summary>
    /// <remarks>Pass this method as the builder for <see cref="PredictiveScore.Influence"/>.</remarks>
    /// <exception cref="ArgumentException">The split belongs to a different model.</exception>
    /// <exception cref="InvalidOperationException">Automatic deletion would be unsafe.</exception>
    public RefitModel LeaveOut(RefitSplit split)
    {
        ArgumentNullException.ThrowIfNull(split);
        return AutomaticLeaveOut(split.Target)(split);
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
        SamplingCheckOptions? checks = null, Action<RefitProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(score);
        var prepare = AutomaticLeaveOut(score.Target);
        return score.RefitFlagged(options, prepare, workers, checks, progress, cancellationToken);
    }

    private Func<RefitSplit, RefitModel> AutomaticLeaveOut(ScoringTarget target)
    {
        var prepare = AutomaticRefit(target);
        return split => new RefitModel(split, prepare(split.Rows));
    }

    private Func<ValidationSplit, ValidationModel> AutomaticRefit(ScoringTarget target)
    {
        if (_hasCustomDensity)
        {
            throw new InvalidOperationException("AddLogDensity can depend on the omitted response. Rebuild the training factors explicitly.");
        }

        if (_observations.Count != 1)
        {
            throw new InvalidOperationException("Automatic deletion requires one observation factor. Another factor could use the same response.");
        }

        var observed = _observations[0];
        if (observed.Terms.Process is not null)
        {
            throw new InvalidOperationException("A joint Gaussian process observation cannot be deleted one row at a time.");
        }

        if (target.DensityId != _densityId || target.Name != observed.Name)
        {
            throw new ArgumentException("Supply a native score from this fitted model and observation.", nameof(target));
        }

        var outcome = _outcomes.Single(row => row.Name == observed.Name);
        var inputs = outcome.Distribution?.Inputs ?? outcome.Successes?.Inputs ?? outcome.Counts?.Inputs;
        if (inputs is null || outcome.Distribution is CustomDistribution || outcome.Counts is CustomCountDistribution ||
            CompiledModel.Order(inputs).Any(node => node.Length != 1))
        {
            throw new InvalidOperationException("Rebuild row-dependent inputs, learned transforms and custom likelihoods on training rows explicitly.");
        }

        var model = new Model(this, priorsOnly: true);
        return split => outcome.Distribution is { } continuous ? split.Prepare(model, split.TrainingLaw(continuous), split.HeldOutLaw(continuous))
            : outcome.Successes is { } successes ? split.Prepare(model, successes, successes)
            : split.Prepare(model, outcome.Counts!, outcome.Counts!);
    }
}
