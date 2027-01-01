// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The state of one scheduled refit. Running, Scoring and Estimating appear only in progress reports.</summary>
public enum RefitStatus
{
    /// <summary>Cancellation prevented the attempt from starting.</summary>
    NotStarted,
    /// <summary>Building, fitting or checking the training model.</summary>
    Running,
    /// <summary>Sampling passed and the held-out likelihood is about to be evaluated.</summary>
    Scoring,
    /// <summary>Sampling passed and the requested score or estimate was computed.</summary>
    Succeeded,
    /// <summary>The sampler had a finding, or a diagnostic was unavailable or incomplete. With one chain, R-hat always is.</summary>
    CheckFailed,
    /// <summary>Building, sampling, scoring or estimating the quantity failed.</summary>
    Failed,
    /// <summary>The attempt started but was canceled.</summary>
    Canceled,
    /// <summary>Sampling passed and the selected quantity is about to be estimated.</summary>
    Estimating,
}
