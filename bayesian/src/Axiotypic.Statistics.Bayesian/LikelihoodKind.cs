// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>What the exponential of one log likelihood term measures.</summary>
/// <remarks>
/// A probability is at most one, so its logarithm cannot be positive. A density can
/// exceed one. For example, a uniform distribution between 0 and 0.5 has density 2.
/// Multiplying by the width of the interval gives total probability 1.
/// </remarks>
public enum LikelihoodKind
{
    /// <summary>The probability of a value that can be counted, such as a number of successes.</summary>
    Probability,
    /// <summary>The probability density of a continuous value. It depends on the unit of measurement.</summary>
    Density,
    /// <summary>Continuous reports with a probability for each censored row and a density for each exact row.</summary>
    Censored,
}
