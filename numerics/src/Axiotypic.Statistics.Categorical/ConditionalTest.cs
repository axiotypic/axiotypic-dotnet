// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>An exact p-value and what it rests on.</summary>
/// <remarks>
/// No p-value can be smaller than the probability of the least likely outcome. If only one outcome is possible, the p-value
/// is 1 and the data say nothing about the hypothesis.
/// </remarks>
public sealed record ConditionalTest
{
    internal ConditionalTest(double pValue, double observedProbability, double unresolvedProbability, long outcomeCount)
    {
        PValue = pValue;
        ObservedProbability = observedProbability;
        UnresolvedProbability = unresolvedProbability;
        OutcomeCount = outcomeCount;
    }

    /// <summary>Gets what made a table more extreme, or null if <see cref="Tail"/> applies.</summary>
    /// <remarks>A result has one of the two. Report it with the p-value.</remarks>
    public TableOrdering? Ordering { get; internal init; }

    /// <summary>Gets which values of the statistics were extreme, or null if <see cref="Ordering"/> applies.</summary>
    /// <remarks>
    /// <see cref="ExactConditional.Compare(ConditionalProblem, IntegerStatistics, ExactTail, EnumerationBudget?, CancellationToken)"/>
    /// and <see cref="ConditionalDistribution.Test"/> use a tail. A comparison of two log-linear models always uses
    /// <see cref="ExactTail.ProbabilityOrder"/>.
    /// </remarks>
    public ExactTail? Tail { get; internal init; }

    /// <summary>Gets the probability of an outcome at least as extreme as the observed one, if the null hypothesis is true.</summary>
    public double PValue { get; }

    /// <summary>Gets the probability of exactly the observed outcome, if the null hypothesis is true.</summary>
    public double ObservedProbability { get; }

    /// <summary>Gets the probability of the other outcomes that rounding cannot tell from a tie with the observed one.</summary>
    /// <remarks>
    /// <see cref="PValue"/> includes it, so the true value is at most this much smaller. It is zero if the calculation used
    /// whole numbers. An offset, or counts too large for whole numbers, can make it positive, but only if the order is that of
    /// the probabilities. Every other order compares whole numbers.
    /// </remarks>
    public double UnresolvedProbability { get; }

    /// <summary>Gets the number of outcomes that the test compared.</summary>
    public long OutcomeCount { get; }

    /// <summary>Gets the observed Pearson statistic or deviance, or null if the order used neither.</summary>
    public double? Statistic { get; internal init; }

    /// <summary>Gets the observed value of the whole-number statistic, or null unless the outcomes have exactly one.</summary>
    /// <remarks>
    /// This is the value that decided the tail, without rounding. If <see cref="IntegerStatistics.FromRatios"/> made the
    /// statistic, divide this by the number in <see cref="IntegerStatistics.Multipliers"/> to return to the original scale.
    /// </remarks>
    public long? IntegerStatistic { get; internal init; }
}
