// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Distributions;

/// <summary>Independent multinomials with separate fixed totals and possibly different category counts.</summary>
/// <remarks>
/// For example, two groups of 20 and 30 people each choose one of three options. The first three counts sum to 20
/// and the next three sum to 30. Each group can have its own probabilities.
/// Vectors concatenate the groups in their declared order. Category indices use that same flat order.
/// </remarks>
public sealed class ProductMultinomialDistribution
{
    private readonly int[] _starts;

    /// <summary>Copies the array of one or more independent groups, including groups with zero trials.</summary>
    public ProductMultinomialDistribution(params MultinomialDistribution[] groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentOutOfRangeException.ThrowIfZero(groups.Length, nameof(groups));
        Groups = groups.ToImmutableArray();
        _starts = new int[groups.Length];
        var length = 0;
        for (var i = 0; i < Groups.Count; i++)
        {
            var group = Groups[i];
            ArgumentNullException.ThrowIfNull(group, nameof(groups));
            _starts[i] = length;
            if (group.Probabilities.Length > Array.MaxLength - length)
                throw new ArgumentException("The combined vector is too long.", nameof(groups));
            length += group.Probabilities.Length;
        }

        CategoryCount = length;
    }

    /// <summary>Gets the groups in input order.</summary>
    public IReadOnlyList<MultinomialDistribution> Groups { get; }

    /// <summary>Gets the starting index of each group in a flat vector.</summary>
    public ReadOnlySpan<int> GroupStarts => _starts;

    /// <summary>Gets the combined number of categories.</summary>
    public int CategoryCount { get; }

    /// <summary>Gets the expected count of a category.</summary>
    public double Mean(int category)
    {
        var group = Group(category, nameof(category));
        return Groups[group].Mean(category - _starts[group]);
    }

    /// <summary>Gets the covariance of two counts. Counts from different groups have zero covariance.</summary>
    public double Covariance(int first, int second)
    {
        var group = Group(first, nameof(first));
        if (group != Group(second, nameof(second)))
            return 0;

        return Groups[group].Covariance(first - _starts[group], second - _starts[group]);
    }

    /// <summary>Gets the marginal binomial law of one category count.</summary>
    public BinomialDistribution Marginal(int category)
    {
        var group = Group(category, nameof(category));
        return Groups[group].Marginal(category - _starts[group]);
    }

    /// <summary>Gets the joint mass. Every group must have its own fixed total.</summary>
    public double Probability(ReadOnlySpan<int> counts) => Math.Exp(LogProbability(counts));

    /// <summary>Gets the sum of the normalized log masses. Impossible counts give minus infinity.</summary>
    public double LogProbability(ReadOnlySpan<int> counts)
    {
        CheckLength(counts.Length, nameof(counts));
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        for (var i = 0; i < Groups.Count; i++)
        {
            var group = Groups[i];
            var log = group.LogProbability(counts.Slice(_starts[i], group.Probabilities.Length));
            if (double.IsNegativeInfinity(log))
                return log;
            sum.Add(log);
        }

        return sum.GetSum();
    }

    /// <summary>Draws a flat vector using the supplied stream in group order.</summary>
    public int[] Sample(IRandomSource rng)
    {
        var counts = new int[CategoryCount];
        Sample(counts, rng);
        return counts;
    }

    /// <summary>Fills one flat vector using the supplied stream in group order.</summary>
    public void Sample(Span<int> destination, IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        CheckLength(destination.Length, nameof(destination));
        for (var i = 0; i < Groups.Count; i++)
            Groups[i].Sample(destination.Slice(_starts[i], Groups[i].Probabilities.Length), rng);
    }

    /// <summary>Draws each group from its own replayable Philox stream.</summary>
    /// <remarks>Uses <see cref="RandomStreamOperation.NumericsMultinomial"/> with job firstJob + group index.
    /// Choose disjoint job ranges or different runs for independent draws. Empty groups keep their job.</remarks>
    public int[] SampleByGroup(ulong seed, long run = 0, long firstJob = 0)
    {
        var streams = new PhiloxStreamRange(seed, RandomStreamOperation.NumericsMultinomial, Groups.Count, run, firstJob);
        var counts = new int[CategoryCount];
        for (var i = 0; i < Groups.Count; i++)
        {
            var rng = PhiloxStreams.Create(seed, streams.Operation, run, firstJob + i);
            Groups[i].Sample(counts.AsSpan(_starts[i], Groups[i].Probabilities.Length), rng);
        }

        return counts;
    }

    private int Group(int category, string parameter)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(category, parameter);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(category, CategoryCount, parameter);
        var position = Array.BinarySearch(_starts, category);
        return position < 0 ? ~position - 1 : position;
    }

    private void CheckLength(int length, string parameter)
    {
        if (length != CategoryCount)
            throw new ArgumentException("Supply one count per category in group order.", parameter);
    }
}
