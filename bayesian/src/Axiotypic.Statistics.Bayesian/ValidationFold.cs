// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One training fit and the scoring units excluded together from it.</summary>
public sealed class ValidationFold
{
    private readonly RefitJob _job;

    internal ValidationFold(RefitJob job, ValidationUnit[] units) => (_job, Units) = (job, Array.AsReadOnly(units));

    /// <summary>Gets the supplied fold key.</summary>
    public int Fold => _job.Key;
    /// <summary>Gets the units in order of first occurrence.</summary>
    public IReadOnlyList<ValidationUnit> Units { get; }
    /// <summary>Gets the resolved sampler settings for this fold.</summary>
    public NutsOptions Options => _job.Options;
    /// <summary>Gets the reserved fit streams, even if the fold never started.</summary>
    public PhiloxStreamRange Streams => _job.Streams;
    /// <summary>Gets the final state of the attempt.</summary>
    public RefitStatus Status => _job.Status;
    /// <summary>Gets the sampling findings, or null if no check finished.</summary>
    public SamplingCheck? Check => _job.Check;
    /// <summary>Gets the exception that stopped the attempt, if any. Its message can include caller data.</summary>
    public Exception? Failure => _job.Failure;
}
