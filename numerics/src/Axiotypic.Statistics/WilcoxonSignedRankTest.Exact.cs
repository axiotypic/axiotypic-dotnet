// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class WilcoxonSignedRankTest
{
    /// <summary>Gets the share of the assignments of the signs that give a rank sum at least as extreme.</summary>
    /// <param name="ties">The number of differences of each size, from the smallest size to the largest.</param>
    /// <param name="ranks">The rank sums.</param>
    /// <param name="alternative">The direction to test.</param>
    private static double GetExactPValue(ReadOnlySpan<int> ties, in SignedRanks ranks, AlternativeHypothesis alternative)
    {
        // Twice the average rank of t differences with b smaller ones is 2b + t + 1. If every t is odd, all are even.
        var step = 2;
        foreach (var tied in ties)
        {
            if (int.IsEvenInteger(tied))
            {
                step = 1;
                break;
            }
        }

        // Changing every sign exchanges the two sums. A sum of at most s is therefore as likely as one of at least the
        // total less s, so only the counts up to the smaller sum are needed.
        var smaller = (int)(Math.Min(ranks.DoubledPositive, ranks.DoubledNegative) / step);
        using var first = new PooledBuffer<double>(smaller + 1);
        using var second = new PooledBuffer<double>(smaller + 1);
        var counts = CountAssignments(ties, step, first.Values, second.Values);
        var below = new NeumaierSum<double>();
        foreach (var count in counts[..smaller])
        {
            below.Add(count);
        }

        // Each of the 2ⁿ assignments is equally likely. Dividing by a power of two does not round.
        var atLeast = 1.0 - Math.ScaleB(below.GetSum(), -ranks.Count);
        below.Add(counts[smaller]);
        var atMost = Math.ScaleB(below.GetSum(), -ranks.Count);
        return alternative switch
        {
            AlternativeHypothesis.Greater => ranks.DoubledPositive >= ranks.DoubledNegative ? atMost : atLeast,
            AlternativeHypothesis.Less => ranks.DoubledPositive <= ranks.DoubledNegative ? atMost : atLeast,
            _ => Math.Min(1.0, 2.0 * atMost),
        };
    }

    /// <summary>Counts the assignments of the signs that give each sum of the positive ranks.</summary>
    /// <remarks>
    /// This takes one difference at a time. A sum of s comes from a sum of s without the difference, or from a sum of s
    /// less its rank with it. Every count is at most 2ⁿ, so for up to 53 differences nothing rounds.
    /// </remarks>
    /// <param name="ties">The number of differences of each size, from the smallest size to the largest.</param>
    /// <param name="step">What to divide twice a rank by, which is 1 or 2.</param>
    /// <param name="counts">Space for the count of every sum from zero to the largest that the caller needs.</param>
    /// <param name="next">Space for as many again.</param>
    /// <returns>The one of the two spaces that holds the counts.</returns>
    private static Span<double> CountAssignments(
        ReadOnlySpan<int> ties, int step, Span<double> counts, Span<double> next)
    {
        counts.Clear();
        next.Clear();
        counts[0] = 1.0;
        var smaller = 0;
        var largest = 0L;
        foreach (var tied in ties)
        {
            var rank = ((2 * smaller) + tied + 1) / step;
            if (rank >= counts.Length)
            {
                // This rank and the later ones are larger than every sum that the caller needs.
                break;
            }

            for (var i = 0; i < tied; i++)
            {
                // The counts beyond the largest sum so far are still zero.
                largest += rank;
                var end = (int)Math.Min(largest + 1, counts.Length);
                counts[..rank].CopyTo(next);
                PinnedPrimitives.Add(counts[rank..end], counts[..(end - rank)], next[rank..end]);
                var previous = counts;
                counts = next;
                next = previous;
            }

            smaller += tied;
        }

        return counts;
    }
}
