// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>
/// A distribution of independent counts that have no known upper limit, such as <see cref="Poisson"/>.
/// </summary>
/// <remarks>
/// It describes data and predictions. Pass it to
/// <see cref="Model.Observe(string, CountDistribution, PoissonResponse)"/> with exact counts,
/// <see cref="Model.Observe(string, CountDistribution, ReadOnlySpan{CountRange})"/> with counts reported as ranges, or
/// <see cref="Model.Outcome(string, CountDistribution, int)"/> with the number of rows. It cannot be the prior of a
/// parameter, because the sampler needs a density that changes smoothly. For counts of successes in a known number of
/// trials, use a <see cref="SuccessDistribution"/>.
/// </remarks>
public abstract class CountDistribution
{
    private readonly (string Name, Expr Value)[] _named;

    // Only this library derives from the type for now, so the members below can still change.
    private protected CountDistribution(params (string Name, Expr Value)[] inputs)
    {
        _named = inputs;
        Inputs = Array.ConvertAll(inputs, input => input.Value);
    }

    /// <summary>Gets the expressions that the distribution depends on, in the order that <see cref="Draw"/> reads.</summary>
    internal Expr[] Inputs { get; }

    /// <summary>Gets the name that a log likelihood reports.</summary>
    internal abstract string Name { get; }

    /// <summary>Gets the expected count, common to all rows or one for each.</summary>
    internal abstract Expr Mean { get; }

    /// <summary>Gets what an error calls an input that <see cref="Accepts"/> refuses.</summary>
    internal abstract string InputName { get; }

    /// <summary>Returns the log probability of each count, with every constant.</summary>
    /// <param name="counts">Exact counts or lower limits, with no missing value.</param>
    /// <param name="upper">Inclusive upper limits, or null if all counts are exact.</param>
    internal abstract Expr LogTerms(PoissonResponse counts, int[]? upper = null);

    /// <summary>Returns whether these finite inputs describe a distribution.</summary>
    internal abstract bool Accepts(ReadOnlySpan<double> inputs);

    /// <summary>Draws a count. The caller checks that the mean fits an <see cref="int"/>.</summary>
    internal abstract int Draw(ReadOnlySpan<double> inputs, IRandomSource rng);

    internal void Validate(object owner, int count, string parameter) =>
        DistributionInputs.Validate(owner, count, null, parameter, _named);
}
