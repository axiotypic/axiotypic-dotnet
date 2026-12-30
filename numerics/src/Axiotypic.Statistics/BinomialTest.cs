// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>The exact binomial test of one proportion.</summary>
/// <remarks>
/// The test asks whether a count of successes in independent trials agrees with a stated probability of success. It adds
/// up the probabilities of a <see cref="BinomialDistribution"/>, so it needs no minimum number of successes. To compare
/// two independent groups use <see cref="FisherExact"/>, and for paired answers use <see cref="McNemar"/>.
/// </remarks>
public static class BinomialTest
{
    // Two probabilities count as equal up to a ratio of 1 + 1 / TieParts.
    private const int TieParts = 10_000_000;

    // Rounding can decide the comparison of two logarithms that are closer to the cutoff than this, relative to one plus
    // their sizes. HypergeometricDistribution uses the same margin.
    private const double DistinctLogarithms = 1.0 / (1L << 40);

    private static readonly double s_tie = Math.Log(1.0 + (1.0 / TieParts));

    /// <summary>Tests whether each trial succeeds with probability <paramref name="nullProbability"/>.</summary>
    /// <param name="successes">The observed number of successes.</param>
    /// <param name="trials">The number of independent trials, which is at least 1.</param>
    /// <param name="nullProbability">The probability of success to test, from 0 to 1.</param>
    /// <param name="tail">
    /// The counts to treat as extreme. <see cref="ExactTail.Upper"/> looks for a probability above the one tested, and
    /// <see cref="ExactTail.Lower"/> for one below it. The other two look in both directions.
    /// </param>
    /// <returns>The observed proportion and the p-value.</returns>
    /// <remarks>
    /// <para>
    /// <see cref="ExactTail.ProbabilityOrder"/> counts another number of successes as equally likely if its probability
    /// is at most 1 + 10⁻⁷ times the observed one. Most probabilities, such as 1/3, are rounded to fit in a
    /// <see cref="double"/>, and an exact comparison would then miss ties.
    /// </para>
    /// <para>
    /// If the probability tested is 0 or 1, only one count is possible. The p-value is 1 for that count. For any other,
    /// it is 0 with <see cref="ExactTail.Doubled"/>, with <see cref="ExactTail.ProbabilityOrder"/> and in the direction
    /// of the difference, and 1 in the opposite direction.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// There are no trials, the number of successes is negative or more than the number of trials, the probability is NaN
    /// or outside 0 to 1, or the tail is unknown.
    /// </exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// var test = BinomialTest.Exact(successes: 3, trials: 4, nullProbability: 0.25, ExactTail.ProbabilityOrder);
    /// double proportion = test.Proportion; // 0.75
    /// double p = test.PValue;              // 13/256, about 0.051
    /// </code>
    /// </example>
    public static BinomialTestResult Exact(int successes, int trials, double nullProbability, ExactTail tail)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(trials);
        ArgumentOutOfRangeException.ThrowIfNegative(successes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(successes, trials);
        if (nullProbability is not (>= 0.0 and <= 1.0))
        {
            throw new ArgumentOutOfRangeException(
                nameof(nullProbability), nullProbability, "The probability must be between 0 and 1.");
        }

        ExactTestResult.Validate(tail);
        var distribution = new BinomialDistribution(trials, nullProbability);
        var pValue = tail == ExactTail.ProbabilityOrder
            ? GetProbabilityNoMoreLikely(distribution, successes)
            : ExactTestResult.GetPValue(distribution, successes, tail);
        return new BinomialTestResult(successes, trials, nullProbability, tail, pValue);
    }

    private static double GetProbabilityNoMoreLikely(BinomialDistribution distribution, int observed)
    {
        var trials = distribution.Trials;
        if (distribution.SuccessProbability is 0.0 or 1.0)
        {
            return distribution.Probability(observed);
        }

        // The probabilities rise to the mode and then fall. The product can round up to a whole number.
        var mode = (int)Math.Min(trials, Math.Floor((trials + 1.0) * distribution.SuccessProbability));
        if (Math.FusedMultiplyAdd(trials + 1.0, distribution.SuccessProbability, -mode) < 0.0)
        {
            mode--;
        }

        var logarithm = distribution.LogProbability(observed);
        if (IsNoMoreLikely(mode))
        {
            return 1.0;
        }

        // Even all possible counts, each this unlikely, add up to less than half of the smallest double. Without this, the
        // comparison below could take long.
        if (logarithm < -800.0)
        {
            return 0.0;
        }

        // Without such a count on one side, its end is one past the last possible count and its tail is zero.
        var below = FindNearest(-1L);
        var above = FindNearest(trials + 1L);
        var tails = distribution.GetScaledTailsAt((int)below).Lower
            + distribution.GetScaledTailsAt((int)(above - 1)).Upper;

        // Removing the scale before adding could round two small tails to zero.
        return Math.Min(DiscreteDistribution.TailScale, tails) / DiscreteDistribution.TailScale;

        // Finds the count nearest to the mode that is no more likely than the observed one, from the mode to an end.
        long FindNearest(long end)
        {
            var tooLikely = (long)mode;
            while (Math.Abs(end - tooLikely) > 1)
            {
                var middle = (end + tooLikely) / 2;
                if (IsNoMoreLikely((int)middle))
                {
                    end = middle;
                }
                else
                {
                    tooLikely = middle;
                }
            }

            return end;
        }

        // Logarithms compare probabilities that are too small for a double.
        bool IsNoMoreLikely(int count)
        {
            var other = distribution.LogProbability(count);
            var excess = other - logarithm - s_tie;
            return Math.Abs(excess) > DistinctLogarithms * (1.0 + Math.Abs(other) + Math.Abs(logarithm))
                ? excess < 0.0
                : IsNoMoreLikelyExactly(distribution, count, observed);
        }
    }

    /// <summary>
    /// Compares the probabilities of two counts as whole numbers, so that a count exactly at the cutoff is a tie.
    /// </summary>
    private static bool IsNoMoreLikelyExactly(BinomialDistribution distribution, int count, int observed)
    {
        // A double is a whole number of parts of a power of two.
        var probability = distribution.SuccessProbability;
        var power = 52 - Math.ILogB(probability);
        var successParts = new BigInteger(Math.ScaleB(probability, power));
        var failureParts = (BigInteger.One << power) - successParts;

        // Each step from a count to the next trades one failure for a success. The ratio of the two probabilities is the
        // product of the ratios of neighbors between them.
        var (low, high) = count < observed ? (count, observed) : (observed, count);
        var steps = high - low;
        var higher = HypergeometricDistribution.Multiply(distribution.Trials - high + 1L, steps)
            * BigInteger.Pow(successParts, steps);
        var lower = HypergeometricDistribution.Multiply(low + 1L, steps) * BigInteger.Pow(failureParts, steps);
        return count < observed
            ? lower * TieParts <= higher * (TieParts + 1)
            : higher * TieParts <= lower * (TieParts + 1);
    }
}
