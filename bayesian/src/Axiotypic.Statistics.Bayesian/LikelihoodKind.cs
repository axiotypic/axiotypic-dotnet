// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>What the exponential of one log likelihood term measures.</summary>
public enum LikelihoodKind
{
    /// <summary>The probability of a value that can be counted, such as a number of successes.</summary>
    Probability,
    /// <summary>The probability density of a continuous value. It depends on the unit of measurement.</summary>
    Density,
}
