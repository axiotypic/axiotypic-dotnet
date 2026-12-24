// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

/// <summary>A distribution of independent counts, such as <see cref="BinomialLikelihood"/>.</summary>
/// <remarks>
/// It describes data and predictions. It cannot be the prior of a parameter, because the sampler needs a density that
/// changes smoothly.
/// </remarks>
public abstract class CountDistribution
{
    // Only this library derives from the type for now, so the members below can still change.
    private protected CountDistribution()
    {
    }

    /// <summary>Gets the name that a log likelihood reports.</summary>
    internal abstract string Name { get; }
}
