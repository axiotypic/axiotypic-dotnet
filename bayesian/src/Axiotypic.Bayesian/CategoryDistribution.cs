// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>
/// A distribution of known totals that are divided among several categories, such as <see cref="DirichletMultinomial"/>.
/// </summary>
/// <remarks>
/// It describes data and predictions. Pass it to <see cref="Model.Observe(string, CategoryDistribution, CountTable)"/>
/// with the counts, or to
/// <see cref="Model.Outcome(string, CategoryDistribution, ReadOnlySpan{int}, IReadOnlyList{string})"/> with the totals
/// and the names of the categories. It cannot be the prior of a parameter, because the sampler needs a density that
/// changes smoothly. For two categories, use a <see cref="SuccessDistribution"/>.
/// </remarks>
public abstract class CategoryDistribution
{
    private readonly (string Name, Expr Value)[] _named;

    // Only this library derives from the type for now, so the members below can still change.
    private protected CategoryDistribution((string Name, Expr Value)[] inputs)
    {
        _named = inputs;
        Inputs = Array.ConvertAll(inputs, input => input.Value);
    }

    /// <summary>Gets the expressions that the distribution depends on, in the order that <see cref="Draw"/> reads.</summary>
    internal Expr[] Inputs { get; }

    /// <summary>Gets the name that a log likelihood reports.</summary>
    internal abstract string Name { get; }

    /// <summary>Gets the number of categories.</summary>
    internal abstract int CategoryCount { get; }

    /// <summary>Gets what an error calls an input that <see cref="Accepts"/> refuses.</summary>
    internal abstract string InputName { get; }

    /// <summary>Returns the log probability of each row of counts, with every constant.</summary>
    internal abstract Expr LogTerms(CountTable counts);

    /// <summary>Returns whether a row can be drawn with these finite inputs.</summary>
    internal abstract bool Accepts(ReadOnlySpan<double> inputs);

    /// <summary>Writes the expected count of each category for a total, which can be zero.</summary>
    internal abstract void Expect(ReadOnlySpan<double> inputs, int total, Span<double> counts);

    /// <summary>Draws the count of each category for a total, which can be zero.</summary>
    internal abstract void Draw(ReadOnlySpan<double> inputs, int total, IRandomSource rng, Span<double> counts);

    /// <summary>Checks the inputs against this model and the numbers of rows and categories.</summary>
    internal void Validate(object owner, int rows, int categories, string parameter)
    {
        if (categories != CategoryCount)
        {
            throw new ArgumentException(
                $"The distribution describes {CategoryCount} categories, but there are {categories}.", parameter);
        }

        DistributionInputs.Validate(owner, rows, null, parameter, _named);
    }
}
