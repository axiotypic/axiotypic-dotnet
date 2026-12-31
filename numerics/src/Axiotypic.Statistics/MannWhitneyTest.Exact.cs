// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class MannWhitneyTest
{
    /// <summary>Gets the share of the assignments of the group labels that give a U at least as extreme.</summary>
    /// <param name="ties">The number of observations with each distinct value, from the lowest value to the highest.</param>
    /// <param name="doubledU">Twice U for the first sample.</param>
    /// <param name="first">The size of the first sample.</param>
    /// <param name="second">The size of the second sample.</param>
    /// <param name="alternative">The direction to test.</param>
    private static double GetExactPValue(
        ReadOnlySpan<int> ties, long doubledU, int first, int second, AlternativeHypothesis alternative)
    {
        if (first > second)
        {
            // The storage grows with the square of the first size, so count for the smaller sample. The two values of U
            // add up to the number of pairs, so one is large when the other is small.
            var opposite = alternative switch
            {
                AlternativeHypothesis.Greater => AlternativeHypothesis.Less,
                AlternativeHypothesis.Less => AlternativeHypothesis.Greater,
                _ => alternative,
            };
            return GetExactPValue(ties, (2L * first * second) - doubledU, second, first, opposite);
        }

        // If every distinct value has an odd number of observations, twice U is always even.
        var step = 2;
        foreach (var tied in ties)
        {
            if (int.IsEvenInteger(tied))
            {
                step = 1;
                break;
            }
        }

        using var buffer = new PooledBuffer<double>(LabelCounts.GetLength(first, second, step));
        using var choices = new PooledBuffer<double>(first + 1);
        var labels = new LabelCounts(buffer.Values, second, step);
        labels.Count(ties, first, choices.Values);

        var counts = labels.For(first, second);
        var observed = (int)(doubledU / step);
        var total = Sum(counts);
        var less = Sum(counts[..(observed + 1)]) / total;
        var greater = Sum(counts[observed..]) / total;
        return alternative switch
        {
            AlternativeHypothesis.Greater => greater,
            AlternativeHypothesis.Less => less,
            _ => Math.Min(1.0, 2.0 * Math.Min(less, greater)),
        };
    }

    private static double Sum(ReadOnlySpan<double> counts)
    {
        var sum = new NeumaierSum<double>();
        foreach (var count in counts)
        {
            sum.Add(count);
        }

        return sum.GetSum();
    }

    /// <summary>
    /// The number of ways to give the labels of the first sample to some of the lowest observations, for each number of
    /// labels and each value of U among those observations.
    /// </summary>
    /// <remarks>
    /// This extends the recurrence of Mann and Whitney (1947) to ties. It adds all the observations with one value at once.
    /// Suppose that t observations have the value, that k of them get the label, and that b observations below them did not.
    /// Then twice U grows by 2kb + k(t - k), and there are C(t, k) ways to choose the k.
    /// </remarks>
    /// <param name="storage">
    /// The counts for no labels, then for one label, and so on. Each part has room for every value of U with that many
    /// labels and the whole second sample.
    /// </param>
    /// <param name="second">The size of the second sample.</param>
    /// <param name="step">The difference in twice U from one count to the next, which is 1 or 2.</param>
    private readonly ref struct LabelCounts(Span<double> storage, int second, int step)
    {
        private readonly Span<double> _storage = storage;

        public static int GetLength(int first, int second, int step) => GetStart(first + 1, second, step);

        /// <summary>
        /// Gets the counts for a number of labels and a number of observations without one. Twice U is at most twice the
        /// product of the two.
        /// </summary>
        public Span<double> For(int labeled, int unlabeled) =>
            _storage.Slice(GetStart(labeled, second, step), (2 * labeled * unlabeled / step) + 1);

        /// <summary>Counts the assignments of all the labels of the first sample.</summary>
        /// <param name="ties">The number of observations with each distinct value.</param>
        /// <param name="first">The size of the first sample.</param>
        /// <param name="choices">Space for one more number than the size of the first sample.</param>
        public void Count(ReadOnlySpan<int> ties, int first, Span<double> choices)
        {
            _storage.Clear();
            _storage[0] = 1.0;
            var seen = 0;
            foreach (var tied in ties)
            {
                FillChoices(tied, choices);
                var after = seen + tied;

                // A count depends on those with fewer labels. Going down leaves them as they were before this value. The
                // part for the same number of labels already holds the ways that give this value none. With too few
                // labels, more observations would be without one than the second sample has.
                for (var labeled = Math.Min(after, first); labeled >= Math.Max(1, after - second); labeled--)
                {
                    var sums = For(labeled, second);
                    for (var added = Math.Max(1, labeled - seen); added <= Math.Min(tied, labeled); added++)
                    {
                        var below = seen - (labeled - added);
                        var earlier = For(labeled - added, below);
                        var gain = ((2 * added * below) + (added * (tied - added))) / step;
                        var part = sums.Slice(gain, earlier.Length);
                        PinnedPrimitives.MultiplyAdd(earlier, choices[added], part, part);
                    }
                }

                seen = after;
            }
        }

        private static int GetStart(int labeled, int second, int step) =>
            labeled + (labeled * (labeled - 1) / step * second);

        /// <summary>Writes the number of ways to choose 0, 1, 2 and so on of the observations with one value.</summary>
        /// <remarks>Adding keeps every number that fits in a double exact. A product could round on the way.</remarks>
        private static void FillChoices(int tied, Span<double> choices)
        {
            choices.Clear();
            choices[0] = 1.0;
            for (var i = 1; i <= tied; i++)
            {
                for (var k = Math.Min(i, choices.Length - 1); k > 0; k--)
                {
                    choices[k] += choices[k - 1];
                }
            }
        }
    }
}
