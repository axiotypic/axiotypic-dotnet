// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Finds orders of the rows that cannot change a comparison of two nested Gaussian models.</summary>
/// <remarks>
/// If two rows have the same predictors in both models, they can exchange their responses without a change of F. The original order
/// is the simplest case. This compares the data and not the fits, so rounding cannot affect it.
/// </remarks>
internal sealed class IdenticalRows
{
    private readonly int[] _rows;
    private readonly int[] _values;
    private readonly long[] _original;

    internal IdenticalRows(RegressionSpec small, RegressionSpec full)
    {
        var responses = (GaussianResponse)full.Response;
        var n = responses.Values.Length;
        _rows = Number(n, (i, j) => full.Design.RowSpan(i).SequenceCompareTo(full.Design.RowSpan(j)));
        // These determine the residual of a row in the smaller model.
        _values = Number(n, (i, j) =>
        {
            var order = responses.Values[i].CompareTo(responses.Values[j]);
            if (order == 0 && full.Offset is { } offset)
            {
                order = offset.Values[i].CompareTo(offset.Values[j]);
            }

            return order != 0 ? order : small.Design.RowSpan(i).SequenceCompareTo(small.Design.RowSpan(j));
        });
        _original = Pair(Enumerable.Range(0, n).ToArray());
    }

    /// <summary>Whether each group of identical rows gets the same responses as in the original order.</summary>
    internal bool KeepsStatistic(int[] order) => Pair(order).AsSpan().SequenceEqual(_original);

    private long[] Pair(int[] order)
    {
        var pairs = new long[order.Length];
        for (var i = 0; i < pairs.Length; i++)
        {
            pairs[i] = (long)_rows[i] * pairs.Length + _values[order[i]];
        }

        Array.Sort(pairs);
        return pairs;
    }

    // Gives equal rows the same number.
    private static int[] Number(int count, Comparison<int> compare)
    {
        var sorted = Enumerable.Range(0, count).ToArray();
        Array.Sort(sorted, compare);
        var numbers = new int[count];
        for (var i = 1; i < count; i++)
        {
            numbers[sorted[i]] = numbers[sorted[i - 1]] + (compare(sorted[i - 1], sorted[i]) == 0 ? 0 : 1);
        }

        return numbers;
    }
}
