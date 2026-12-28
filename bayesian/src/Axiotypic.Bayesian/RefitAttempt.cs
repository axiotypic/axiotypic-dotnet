// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Bayesian;

/// <summary>The stream, checks and result of one scheduled refit. An attempt is never retried.</summary>
public sealed class RefitAttempt
{
    internal RefitAttempt(PointwiseScore original, NutsOptions options)
    {
        Original = original;
        Options = options;
        Streams = new PhiloxStreamRange(options.Seed, InferenceOperation.Fit, options.Chains);
    }

    /// <summary>Gets the original score, unit key, Pareto k and warning, even after a replacement.</summary>
    public PointwiseScore Original { get; }
    /// <summary>Gets the resolved settings, including the reserved seed and single sampler worker.</summary>
    public NutsOptions Options { get; }
    /// <summary>Gets the assigned fit streams, even if this attempt never started.</summary>
    public PhiloxStreamRange Streams { get; }
    /// <summary>Gets the final state.</summary>
    public RefitStatus Status { get; internal set; }
    /// <summary>Gets the findings and unavailable diagnostics, or null if no check finished.</summary>
    public SamplingCheck? Check { get; internal set; }
    internal ElementSummary? Estimate { get; set; }

    /// <summary>Gets the joint log predictive density only after successful scoring. Influence leaves it null.</summary>
    public double? Elpd { get; internal set; }
    /// <summary>Gets the exception that stopped the attempt, if any. Its message can include caller data.</summary>
    public Exception? Failure { get; internal set; }
}
