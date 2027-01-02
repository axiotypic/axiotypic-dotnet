// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>
/// A distribution of independent counts that have no known upper limit, such as <see cref="Poisson"/>.
/// </summary>
/// <remarks>
/// It describes data and predictions. Pass it to <see cref="Model.ObserveCounts"/> with exact counts,
/// <see cref="Model.Observe(string, CountDistribution, PoissonResponse)"/> with exact counts from a response,
/// <see cref="Model.Observe(string, CountDistribution, ReadOnlySpan{CountRange})"/> with counts reported as ranges, or
/// <see cref="Model.Outcome(string, CountDistribution, int)"/> with the number of rows. It cannot be the prior of a
/// parameter, because the sampler needs a density that changes smoothly. For counts of successes in a known number of
/// trials, use a <see cref="SuccessDistribution"/>. To supply your own log probabilities, use
/// <see cref="CustomCountDistribution"/>.
/// </remarks>
public abstract class CountDistribution
{
    private readonly (string Name, Expr Value)[] _named;

    // Only this library derives from the type, so the members below can change.
    private protected CountDistribution(params (string Name, Expr Value)[] inputs)
        : this(Array.ConvertAll(inputs, input => input.Value), inputs)
    {
    }

    // The named expressions can include a mean that is not an input. All of them must fit the rows and the model.
    private protected CountDistribution(Expr[] inputs, params (string Name, Expr Value)[] named)
    {
        _named = named;
        Inputs = inputs;
    }

    // Use the same logarithm for the likelihood and predictions. For example, 1 − Logistic(x) can round to zero.
    private protected static (Expr Mean, Expr? Log) ResolveMean(Expr mean)
    {
        var log = Functions.KnownLogarithm(mean);
        return (Functions.ValueFromLog(mean, log), log);
    }

    /// <summary>Returns one log probability per count, including all constants, without adding evidence.</summary>
    /// <remarks>
    /// An impossible count gives minus infinity. Use <see cref="Functions.LogAddExp"/> or
    /// <see cref="Functions.LogSumExp"/> to combine alternatives before calling <see cref="Model.AddLogDensity"/>.
    /// If a <see cref="CustomCountDistribution"/> gives a log probability above zero, any calculation that reads it throws
    /// <see cref="ArithmeticException"/> and names the distribution.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The counts are null.</exception>
    /// <exception cref="ArgumentException">
    /// A count is missing, the inputs do not fit the rows or each other, or the formula of a
    /// <see cref="CustomCountDistribution"/> does not give one term per count, uses a parameter that no input depends on or
    /// gives a constant log probability above zero.
    /// </exception>
    public Expr LogProbabilities(PoissonResponse counts)
    {
        ValidateCounts(counts, null, nameof(counts));
        return CheckedTerms(Name, counts, null, nameof(counts));
    }

    /// <summary>Copies the ranges and returns one log probability per inclusive range without adding evidence.</summary>
    /// <exception cref="ArgumentOutOfRangeException">There are no rows.</exception>
    /// <exception cref="ArgumentException">
    /// The inputs do not fit the rows or each other, or the distribution does not support the supplied ranges. A
    /// <see cref="CustomCountDistribution"/> supports only rows whose two limits are equal.
    /// </exception>
    [OverloadResolutionPriority(-1)]
    public Expr LogProbabilities(ReadOnlySpan<CountRange> counts)
    {
        var (lower, upper) = Limits(counts, null, nameof(counts));
        return CheckedTerms(Name, lower, upper, nameof(counts));
    }

    internal void ValidateCounts(PoissonResponse counts, object? owner, string parameter)
    {
        ArgumentNullException.ThrowIfNull(counts);
        DistributionInputs.Validate(owner, counts.Count, null, parameter, _named);
        var missing = counts.Missing.IndexOf(true);
        if (missing >= 0)
        {
            throw new ArgumentException($"Missing count at row {missing}.", nameof(counts));
        }
    }

    internal (PoissonResponse Lower, int[]? Upper) Limits(ReadOnlySpan<CountRange> counts, object? owner, string parameter)
    {
        ArgumentOutOfRangeException.ThrowIfZero(counts.Length, nameof(counts));
        DistributionInputs.Validate(owner, counts.Length, null, parameter, _named);
        var lower = new int[counts.Length];
        var upper = new int[counts.Length];
        for (var i = 0; i < counts.Length; i++)
        {
            lower[i] = counts[i].Lower;
            upper[i] = counts[i].Upper;
        }

        // All singletons have the same graph and scoring target as ordinary counts.
        return (Response.Poisson(lower), lower.AsSpan().SequenceEqual(upper) ? null : upper);
    }

    /// <summary>Gets the expressions that the distribution depends on, in the order that <see cref="Draw"/> reads.</summary>
    internal Expr[] Inputs { get; }

    /// <summary>Gets the name that a log likelihood reports.</summary>
    internal abstract string Name { get; }

    /// <summary>Gets the expected count, common to all rows or one for each, when supplied.</summary>
    internal abstract Expr? Mean { get; }

    internal virtual bool CanDraw => true;

    /// <summary>Gets whether a draw needs a mean that fits an <see cref="int"/>.</summary>
    internal virtual bool ChecksMean => true;

    /// <summary>Gets what an error calls an input that <see cref="Accepts"/> refuses.</summary>
    internal abstract string InputName { get; }

    /// <summary>Returns the log probability of each count, with every constant.</summary>
    /// <param name="counts">Exact counts or lower limits, with no missing value.</param>
    /// <param name="upper">Inclusive upper limits, or null if all counts are exact.</param>
    /// <param name="parameter">The caller's argument that an error about the distribution names.</param>
    internal abstract Expr LogTerms(PoissonResponse counts, int[]? upper = null, string? parameter = null);

    /// <summary>Returns the same terms, with a check of each row if the caller supplied the formula.</summary>
    /// <param name="name">What an error calls the terms, which is the response or, without one, the distribution.</param>
    /// <param name="counts">Exact counts or lower limits, with no missing value.</param>
    /// <param name="upper">Inclusive upper limits, or null if all counts are exact.</param>
    /// <param name="parameter">The caller's argument that an error about the distribution names.</param>
    internal virtual Expr CheckedTerms(string name, PoissonResponse counts, int[]? upper, string? parameter) =>
        LogTerms(counts, upper, parameter);

    /// <summary>Returns whether these finite inputs describe a distribution.</summary>
    internal abstract bool Accepts(ReadOnlySpan<double> inputs);

    /// <summary>Draws a count. If <see cref="ChecksMean"/> is true, the caller first checks the mean.</summary>
    internal abstract int Draw(ReadOnlySpan<double> inputs, IRandomSource rng);

    internal void Validate(object owner, int count, string parameter) =>
        DistributionInputs.Validate(owner, count, null, parameter, _named);
}
