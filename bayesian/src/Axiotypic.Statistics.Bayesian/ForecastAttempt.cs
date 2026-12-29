// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One forecast from an expanding history, including any rejected approximation.</summary>
public sealed class ForecastAttempt
{
    private readonly RefitJob _job;

    internal ForecastAttempt(RefitJob job, ObservationTarget target, int horizon)
    {
        _job = job;
        Origin = target.RowKeys[TrainingCutoff - 1];
        Keys = Array.AsReadOnly(Enumerable.Range(TrainingCutoff, horizon).Select(i => target.RowKeys[i]).ToArray());
    }

    /// <summary>Gets the key of the last observation known at this origin.</summary>
    public string Origin { get; }
    /// <summary>Gets the exclusive training cutoff, also the zero-based index of the first forecast row.</summary>
    public int TrainingCutoff => _job.Key;
    /// <summary>Gets the forecast row keys in time order, including those of an unfinished forecast.</summary>
    public IReadOnlyList<string> Keys { get; }
    /// <summary>Gets the sampler settings reserved for a full fit at this origin.</summary>
    public NutsOptions Options => _job.Options;
    /// <summary>Gets the reserved streams, even when unused.</summary>
    public PhiloxStreamRange Streams => _job.Streams;
    /// <summary>Gets the final state of this attempt.</summary>
    public RefitStatus Status => _job.Status;
    /// <summary>Gets the sampling check for a full fit here, or null when no such check finished.</summary>
    public SamplingCheck? Check => _job.Check;
    /// <summary>Gets the exception that interrupted this forecast, if any.</summary>
    public Exception? Failure => _job.Failure;
    /// <summary>Gets the earlier fit used to attempt an importance update, if any.</summary>
    public string? SourceOrigin { get; internal set; }
    /// <summary>Gets the weight diagnostics, retained even when the update required a refit.</summary>
    public WeightCheck? Weights { get; internal set; }
    /// <summary>Gets the reason an attempted approximation required a full refit, even if the refit failed.</summary>
    public string? RefitReason { get; internal set; }
    /// <summary>Gets whether a successful score uses the earlier fit with updated weights.</summary>
    public bool UsedApproximation => Elpd.HasValue && SourceOrigin is not null && RefitReason is null;
    /// <summary>Gets whether a successful full refit replaced a rejected approximation.</summary>
    public bool IsReplacement => Elpd.HasValue && RefitReason is not null;
    /// <summary>Gets the forecast mean at each step, or null if unavailable.</summary>
    public IReadOnlyList<double>? Predictions { get; internal set; }
    /// <summary>Gets the joint log predictive density of this window, or null if unsuccessful.</summary>
    public double? Elpd { get; internal set; }
}
