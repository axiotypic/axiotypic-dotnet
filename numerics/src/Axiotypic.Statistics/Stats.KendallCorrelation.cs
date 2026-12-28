// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Stats
{
    /// <summary>
    /// Gets Kendall's rank correlation, tau-b, of two sequences of the same length, with at least two pairs.
    /// </summary>
    /// <inheritdoc cref="KendallCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    public static T KendallCorrelation<T>(this ReadOnlySpan<T> x, ReadOnlySpan<T> y)
        where T : struct, IFloatingPointIeee754<T>
    {
        return KendallCorrelation<T, T, T>(x, y);
    }

    /// <summary>
    /// Gets Kendall's rank correlation, tau-b, of two sequences of the same length, with at least two pairs,
    /// computed in <see cref="double"/> and converted to <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Take any two of the pairs. They agree if the one with the larger x also has the larger y, and disagree if it
    /// has the smaller. The result is the number that agree less the number that disagree, over the geometric mean of
    /// the numbers that differ in x and in y. It is from -1 to 1. Without equal values it is the share that agree
    /// less the share that disagree.
    /// </para>
    /// <para>
    /// It depends only on order, so an infinity counts as the largest or smallest value. It is NaN if a value is
    /// missing, or if every value of either sequence is the same. The counts are exact, and the time grows as a sort
    /// does. Ranks are kept in buffers rented from <see cref="ArrayPool{T}.Shared"/>.
    /// </para>
    /// <para>
    /// Dividing by that mean allows for equal values, as
    /// <see href="https://doi.org/10.1093/biomet/33.3.239">Kendall (1945)</see> proposed. The pairs are counted by the
    /// method of <see href="https://doi.org/10.1080/01621459.1966.10480879">Knight (1966)</see>.
    /// </para>
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The sequences differ in length, or have fewer than two
    /// pairs.</exception>
    public static TResult KendallCorrelation<TX, TY, TResult>(this ReadOnlySpan<TX> x, ReadOnlySpan<TY> y)
        where TX : struct, INumber<TX>
        where TY : struct, INumber<TY>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ValidatePairs(x.Length, y.Length);

        using var bufferX = new PooledBuffer<double>(x.Length);
        using var bufferY = new PooledBuffer<double>(y.Length);
        var ranksX = bufferX.Values;
        var ranksY = bufferY.Values;

        return TryGetMeanRanks(x, ranksX) && TryGetMeanRanks(y, ranksY)
            ? TResult.CreateChecked(GetTauB(ranksX, ranksY))
            : TResult.NaN;
    }

    /// <summary>
    /// Gets tau-b by the method of Knight (1966): sort the pairs by x, and count the exchanges that then sort them by
    /// y. Both spans are sorted.
    /// </summary>
    private static double GetTauB(Span<double> x, Span<double> y)
    {
        x.Sort(y);

        // Pairs with equal x neither agree nor disagree. In order of y they need no exchanges.
        var equalX = 0L;
        var equalBoth = 0L;

        for (var start = 0; start < x.Length;)
        {
            var end = GetEndOfRun(x, start);
            var run = y[start..end];
            run.Sort();
            equalX += CountPairs(run.Length);
            equalBoth += CountEqualPairs(run);
            start = end;
        }

        var disagree = SortAndCountExchanges(y);
        var equalY = CountEqualPairs(y);

        // The largest count is less than 2⁶¹, so none of this overflows.
        var pairs = CountPairs(x.Length);
        var differX = pairs - equalX;
        var differY = pairs - equalY;
        var agree = differX - equalY + equalBoth - disagree;

        // With no differences on one side this is zero over zero.
        return (agree - disagree) / Math.Sqrt((double)differX * differY);
    }

    private static long CountPairs(long count)
    {
        return count * (count - 1) / 2;
    }

    /// <summary>Counts the pairs of equal values in a sorted span.</summary>
    private static long CountEqualPairs(ReadOnlySpan<double> sorted)
    {
        var count = 0L;

        for (var start = 0; start < sorted.Length;)
        {
            var end = GetEndOfRun(sorted, start);
            count += CountPairs(end - start);
            start = end;
        }

        return count;
    }

    private static int GetEndOfRun(ReadOnlySpan<double> sorted, int start)
    {
        var end = start + 1;

        while (end < sorted.Length && sorted[end] == sorted[start])
        {
            end++;
        }

        return end;
    }

    /// <summary>
    /// Sorts the values, and counts the pairs that were in descending order. That is how many exchanges of neighbors
    /// would sort them.
    /// </summary>
    private static long SortAndCountExchanges(Span<double> values)
    {
        using var buffer = new PooledBuffer<double>(values.Length);
        var source = values;
        var target = buffer.Values;
        var exchanges = 0L;

        // Merge neighboring runs until one is left. A long keeps the width from overflowing.
        for (var width = 1L; width < values.Length; width *= 2)
        {
            for (var start = 0L; start < values.Length; start += 2 * width)
            {
                var middle = (int)Math.Min(start + width, values.Length);
                var end = (int)Math.Min(start + (2 * width), values.Length);
                var left = (int)start;
                var right = middle;

                for (var i = left; i < end; i++)
                {
                    if (right == end || (left < middle && source[left] <= source[right]))
                    {
                        target[i] = source[left++];
                    }
                    else
                    {
                        // This value moves in front of everything still on the left.
                        exchanges += middle - left;
                        target[i] = source[right++];
                    }
                }
            }

            var swap = source;
            source = target;
            target = swap;
        }

        source.CopyTo(values);
        return exchanges;
    }
}
