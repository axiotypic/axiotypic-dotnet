// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>The result of evaluating a candidate starting position.</summary>
public enum StartStatus
{
    /// <summary>The position and its gradient were usable.</summary>
    Accepted,
    /// <summary>The log density was not finite.</summary>
    NonfiniteDensity,
    /// <summary>The log density was finite but its gradient was not.</summary>
    NonfiniteGradient,
}
