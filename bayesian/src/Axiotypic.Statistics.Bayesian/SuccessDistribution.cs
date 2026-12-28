// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>
/// A distribution of independent counts of successes in known numbers of trials, such as <see cref="Binomial"/>
/// or <see cref="BetaBinomial"/>.
/// </summary>
/// <remarks>
/// It describes data and predictions. Pass it to
/// <see cref="Model.Observe(string, SuccessDistribution, BinomialResponse)"/> with the counts and their trials, or to
/// <see cref="Model.Outcome(string, SuccessDistribution, ReadOnlySpan{int})"/> with the trials alone. It cannot be the
/// prior of a parameter, because the sampler needs a density that changes smoothly. For counts without a number of
/// trials, use a <see cref="CountDistribution"/>.
/// </remarks>
public abstract class SuccessDistribution
{
    private readonly (string Name, Expr Value)[] _named;

    // Only this library derives from the type, so the members below can change.
    private protected SuccessDistribution(params (string Name, Expr Value)[] inputs)
        : this(Array.ConvertAll(inputs, input => input.Value), inputs)
    {
    }

    // Validate the caller's inputs separately, before arithmetic combines their element names.
    private protected SuccessDistribution(Expr[] inputs, params (string Name, Expr Value)[] named)
    {
        _named = named;
        Inputs = inputs;
    }

    /// <summary>Returns one log probability per row of trials, including all constants, without adding evidence.</summary>
    /// <exception cref="ArgumentNullException">The counts are null.</exception>
    /// <exception cref="ArgumentException">
    /// A count or its number of trials is missing, or the inputs do not fit the rows or each other.
    /// </exception>
    public Expr LogProbabilities(BinomialResponse counts)
    {
        ValidateCounts(counts, null, nameof(counts));
        return LogTerms(counts);
    }

    internal void ValidateCounts(BinomialResponse counts, object? owner, string parameter)
    {
        ArgumentNullException.ThrowIfNull(counts);
        DistributionInputs.Validate(owner, counts.Count, null, parameter, _named);
        CheckComplete(counts);
    }

    internal static void CheckComplete(BinomialResponse counts)
    {
        for (var i = 0; i < counts.Count; i++)
        {
            if (counts.MissingSuccesses[i] || counts.MissingTrials[i])
            {
                throw new ArgumentException($"Missing count at row {i}.", nameof(counts));
            }
        }
    }

    /// <summary>Gets the expressions that the distribution depends on, in the order that <see cref="Draw"/> reads.</summary>
    internal Expr[] Inputs { get; }

    /// <summary>Gets the name that a log likelihood reports.</summary>
    internal abstract string Name { get; }

    /// <summary>Gets the expected share of successes, common to all rows or one for each.</summary>
    internal abstract Expr Probability { get; }

    /// <summary>Gets what an error calls an input that <see cref="Accepts"/> refuses.</summary>
    internal abstract string InputName { get; }

    /// <summary>Returns the log probability of each count, with every constant.</summary>
    /// <param name="counts">Counts with no missing value.</param>
    internal abstract Expr LogTerms(BinomialResponse counts);

    /// <summary>Returns whether a count can be drawn with these finite inputs.</summary>
    internal abstract bool Accepts(ReadOnlySpan<double> inputs);

    /// <summary>Draws the number of successes in a number of trials, which can be zero.</summary>
    internal abstract int Draw(ReadOnlySpan<double> inputs, int trials, IRandomSource rng);

    internal void Validate(object owner, int count, string parameter) =>
        DistributionInputs.Validate(owner, count, null, parameter, _named);
}
