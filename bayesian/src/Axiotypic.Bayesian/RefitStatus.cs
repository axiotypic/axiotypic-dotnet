// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

/// <summary>The state of one scheduled refit. Running and Scoring appear only in progress reports.</summary>
public enum RefitStatus
{
    /// <summary>Cancellation prevented the attempt from starting.</summary>
    NotStarted,
    /// <summary>Building, fitting or checking the training model.</summary>
    Running,
    /// <summary>Sampling passed and the held-out likelihood is about to be evaluated.</summary>
    Scoring,
    /// <summary>Sampling passed and the joint log score was computed.</summary>
    Succeeded,
    /// <summary>The sampler had a finding or a diagnostic was unavailable.</summary>
    CheckFailed,
    /// <summary>Building, sampling or scoring failed.</summary>
    Failed,
    /// <summary>The attempt started but was canceled.</summary>
    Canceled,
}
