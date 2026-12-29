// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>What <see cref="BayesianLogit"/> did with one study.</summary>
public sealed class BayesianLogitResult
{
    internal BayesianLogitResult(MethodOutcome outcome, SamplingRecord? sampling = null, Posterior? posterior = null, SamplingCheck? check = null) =>
        (Outcome, Sampling, Posterior, Check) = (outcome, sampling, posterior, check);

    /// <summary>Gets the outcome to give to <see cref="AnalysisRun.Record"/>.</summary>
    /// <remarks>
    /// After sampling, the detail <c>samplingCheck</c> is <c>passed</c> or <c>failed</c>. If it is <c>failed</c>, the estimates
    /// are still there, and <c>samplingProblems</c> says what was wrong.
    /// </remarks>
    public MethodOutcome Outcome { get; }

    /// <summary>Gets the record of the sampler, or null if it never started or the caller stopped it.</summary>
    /// <remarks>It holds private starting points. A saved run does not hold it, so save it on its own if you need it.</remarks>
    public SamplingRecord? Sampling { get; }

    /// <summary>Gets the draws, or null if the sampler gave none.</summary>
    /// <remarks>
    /// It has the variable <c>coefficients</c>, with one element for each column of the design, and the variable <c>estimands</c>,
    /// with one element for each estimand of the method. A saved run does not hold it, so save it on its own if you need it.
    /// </remarks>
    public Posterior? Posterior { get; }

    /// <summary>Gets the check of the draws with the limits in the plan, or null if there are no draws.</summary>
    public SamplingCheck? Check { get; }
}
