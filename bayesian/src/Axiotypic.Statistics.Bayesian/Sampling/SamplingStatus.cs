// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>The status of one recorded sampling call.</summary>
public enum SamplingStatus
{
    /// <summary>The sampler has yet to accept the monitor.</summary>
    Waiting,
    /// <summary>The sampler is preparing the run or waiting for its chains to finish.</summary>
    Running,
    /// <summary>All chains completed successfully.</summary>
    Completed,
    /// <summary>The sampler observed the caller's cancellation request and stopped its workers.</summary>
    Canceled,
    /// <summary>The sampler stopped after an error or a rejected start.</summary>
    Failed,
}
