// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

/// <summary>A distribution of independent counts, such as <see cref="BinomialLikelihood"/> or <see cref="PoissonLikelihood"/>.</summary>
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

    /// <summary>Finds the argument of an exponential or of a lookup of one.</summary>
    private protected static Expr? Logarithm(Expr value) => value.Operation switch
    {
        Operation.Exp => value.Left,
        Operation.Gather when Logarithm(value.Left!) is { } log => Functions.Gather(log, value.Indices),
        _ => null,
    };
}
