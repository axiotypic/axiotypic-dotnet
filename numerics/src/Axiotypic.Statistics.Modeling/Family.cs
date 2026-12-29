// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>The sampling distribution of the observations.</summary>
public enum Family
{
    /// <summary>Normally distributed observations.</summary>
    Gaussian,
    /// <summary>Success counts out of known trial counts, including Bernoulli data.</summary>
    Binomial,
    /// <summary>Event counts with a non-negative expectation per observation.</summary>
    Poisson,
}
