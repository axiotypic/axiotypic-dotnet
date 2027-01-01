// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed class RowRunsTests
{
    // Runs of 1, 20, 7, 12 and 3 rows. The second and the last look up the same element.
    private static readonly int[] s_indices =
        [4, .. Enumerable.Repeat(2, 20), .. Enumerable.Repeat(0, 7), .. Enumerable.Repeat(3, 12), 2, 2, 2];

    // No factor, a common one and one for each row, each added and subtracted.
    [Theory]
    [InlineData(0, 1)]
    [InlineData(0, -1)]
    [InlineData(1, 1)]
    [InlineData(1, -1)]
    [InlineData(2, 1)]
    [InlineData(2, -1)]
    public void EveryRangeOfRowsMatchesOneRowAtATime(int kind, int sign)
    {
        var runs = RowRuns.Find(s_indices);
        Assert.NotNull(runs);
        // Any order gives the exact sum of integers.
        double[] derivatives = [.. Enumerable.Range(0, s_indices.Length).Select(i => (double)((i * i) - 300))];
        double[] factors = kind == 0 ? [] : kind == 1 ? [3] : [.. Enumerable.Range(0, s_indices.Length).Select(i => 20.0 - i)];
        for (var first = 0; first < s_indices.Length; first++)
        {
            for (var count = 1; count <= s_indices.Length - first; count++)
            {
                var factor = kind == 2 ? factors.AsSpan(first, count) : factors;
                double[] elements = [1, 2, 3, 4, 5];
                double[] expected = [1, 2, 3, 4, 5];
                var rows = derivatives[first..(first + count)];
                for (var i = 0; i < count; i++)
                {
                    var weight = sign * (kind == 0 ? 1 : factor[kind == 1 ? 0 : i]);
                    expected[s_indices[first + i]] += weight * rows[i];
                    rows[i] += weight * elements[s_indices[first + i]];
                }

                double[] actual = [1, 2, 3, 4, 5];
                runs.Accumulate(actual, sign, s_indices, derivatives.AsSpan(first, count), factor, first);
                Assert.Equal(expected, actual);
                actual = derivatives[first..(first + count)];
                runs.Add(elements, sign, s_indices, factor, first, actual);
                Assert.Equal(rows, actual);
            }
        }
    }

    // The sum of a run can overflow although every product with the common factor is finite.
    [Theory]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(40)]
    public void ACommonFactorCanBringARunBackIntoRange(int length)
    {
        int[] indices = new int[length];
        double[] target = [0];
        RowRuns.Find(indices)!.Accumulate(target, 1, indices, [.. Enumerable.Repeat(1e308, length)], [1.0 / length], 0);
        Assert.Equal(1e308, target[0], 1e294);
    }

    // The derivatives cancel, but the product of each with the common factor overflows.
    [Theory]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(40)]
    public void ACommonFactorThatOverflowsIsSeen(int length)
    {
        int[] indices = new int[length];
        double[] target = [0];
        double[] upstream = [1e308, -1e308, 1e308, -1e308, .. new double[length - 4]];
        RowRuns.Find(indices)!.Accumulate(target, 1, indices, upstream, [2], 0);
        Assert.False(double.IsFinite(target[0]));
    }

    [Fact]
    public void ShortRunsAreNotWorthASeparateSum()
    {
        Assert.NotNull(RowRuns.Find(Cycle(RowRuns.MinimumAverage)));
        Assert.Null(RowRuns.Find(Cycle(RowRuns.MinimumAverage - 1)));
        Assert.Null(RowRuns.Find([0]));

        static int[] Cycle(int length) => [.. Enumerable.Range(0, 60).Select(i => i / length % 3)];
    }
}
