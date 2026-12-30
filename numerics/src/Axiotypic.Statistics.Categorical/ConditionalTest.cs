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
    internal ConditionalTest(double pValue, double observedProbability, double unresolvedProbability, long outcomeCount,
        double? statistic)
    {
        PValue = pValue;
        ObservedProbability = observedProbability;
        UnresolvedProbability = unresolvedProbability;
        OutcomeCount = outcomeCount;
        Statistic = statistic;
    }

    /// <summary>Gets the probability of an outcome at least as extreme as the observed one, if the null hypothesis is true.</summary>
    public double PValue { get; }

    /// <summary>Gets the probability of exactly the observed outcome, if the null hypothesis is true.</summary>
    public double ObservedProbability { get; }

    /// <summary>Gets the probability of the other outcomes that rounding cannot tell from a tie with the observed one.</summary>
    /// <remarks>
    /// <see cref="PValue"/> includes it, so the true value is at most this much smaller. It is zero if the calculation used
    /// whole numbers. An offset, or counts too large for whole numbers, can make it positive.
    /// </remarks>
    public double UnresolvedProbability { get; }

    /// <summary>Gets the number of outcomes that the test compared.</summary>
    public long OutcomeCount { get; }

    /// <summary>Gets the observed statistic, or null if the test ordered the outcomes by their probabilities.</summary>
    public double? Statistic { get; }
}
