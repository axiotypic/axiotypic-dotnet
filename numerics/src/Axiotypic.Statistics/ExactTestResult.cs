// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>The result of <see cref="FisherExact"/> or an exact <see cref="McNemar"/> test.</summary>
/// <remarks>
/// The p-value adds up exact probabilities and uses no large-sample approximation. No p-value can be smaller than the
/// probability of the least likely count, which can be large if there are few observations. If <see cref="Support"/>
/// holds one count, the p-value is 1 and the data say nothing about the hypothesis.
/// </remarks>
public readonly record struct ExactTestResult
{
    internal ExactTestResult(DiscreteDistribution distribution, (int Lower, int Upper) support, int observed,
        ExactTail tail, double pValue)
    {
        Observed = observed;
        ObservedProbability = distribution.Probability(observed);
        Support = support;
        Tail = tail;
        PValue = pValue;
    }

    /// <summary>Gets the observed count that the test compares with the other possible counts.</summary>
    public int Observed { get; }

    /// <summary>Gets the probability of exactly the observed count if the null hypothesis is true.</summary>
    public double ObservedProbability { get; }

    /// <summary>
    /// Gets the smallest and the largest count that the fixed totals allow. Every count between them is possible.
    /// </summary>
    public (int Lower, int Upper) Support { get; }

    /// <summary>Gets the counts that the p-value covers.</summary>
    public ExactTail Tail { get; }

    /// <summary>
    /// Gets the probability of a count at least as extreme as the observed one, as <see cref="Tail"/> defines it, if
    /// the null hypothesis is true.
    /// </summary>
    public double PValue { get; }

    /// <summary>Gets a one-sided p-value or twice the smaller one.</summary>
    internal static double GetPValue(DiscreteDistribution distribution, int observed, ExactTail tail)
    {
        // Both tails include the observed count, so they need different cutoffs. Evaluate only the ones requested.
        double Lower() => distribution.GetScaledTailsAt(observed).Lower;
        double Upper() => distribution.GetScaledTailsAt(observed - 1).Upper;
        var scaled = tail switch
        {
            ExactTail.Lower => Lower(),
            ExactTail.Upper => Upper(),
            _ => Math.Min(DiscreteDistribution.TailScale, 2.0 * Math.Min(Lower(), Upper())),
        };

        // Removing the scale before doubling could round a p-value to zero that a double can hold.
        return scaled / DiscreteDistribution.TailScale;
    }

    internal static void Validate(ExactTail tail)
    {
        if (tail is < ExactTail.Lower or > ExactTail.ProbabilityOrder)
        {
            throw new ArgumentOutOfRangeException(nameof(tail), tail, "The tail is unknown.");
        }
    }
}
