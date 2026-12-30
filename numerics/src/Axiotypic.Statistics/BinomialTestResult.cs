// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>The result of a <see cref="BinomialTest"/>.</summary>
/// <remarks>
/// The p-value adds up exact probabilities and uses no large-sample approximation. With few trials, even the least likely
/// count can have a large p-value, so that no result could count against the null hypothesis.
/// </remarks>
public readonly record struct BinomialTestResult
{
    internal BinomialTestResult(int successes, int trials, double nullProbability, ExactTail tail, double pValue)
    {
        Successes = successes;
        Trials = trials;
        NullProbability = nullProbability;
        Tail = tail;
        PValue = pValue;
    }

    /// <summary>Gets the observed number of successes.</summary>
    public int Successes { get; }

    /// <summary>Gets the number of trials.</summary>
    public int Trials { get; }

    /// <summary>Gets the observed proportion of successes, which estimates the probability of success.</summary>
    public double Proportion => (double)Successes / Trials;

    /// <summary>Gets the probability of success that the test compares with the observed count.</summary>
    public double NullProbability { get; }

    /// <summary>Gets the counts that the p-value covers.</summary>
    public ExactTail Tail { get; }

    /// <summary>
    /// Gets the probability of a count at least as extreme as the observed one, as <see cref="Tail"/> defines it, if
    /// the null hypothesis is true.
    /// </summary>
    public double PValue { get; }
}
