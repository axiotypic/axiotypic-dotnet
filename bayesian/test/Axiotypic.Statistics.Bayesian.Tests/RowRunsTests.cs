// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed class RowRunsTests
{
    // Runs of 1, 20, 7, 12 and 3 rows. The second and the last look up the same element.
    private static readonly int[] s_indices =
        [4, .. Enumerable.Repeat(2, 20), .. Enumerable.Repeat(0, 7), .. Enumerable.Repeat(3, 12), 2, 2, 2];

    [Fact]
    public void EveryRangeOfRowsAddsToTheElementsThatItLooksUp()
    {
        var runs = RowRuns.Find(s_indices);
        Assert.NotNull(runs);
        // Any order gives the exact sum of integers.
        double[] derivatives = [.. Enumerable.Range(0, s_indices.Length).Select(i => (double)((i * i) - 300))];
        for (var first = 0; first < s_indices.Length; first++)
        {
            for (var count = 1; count <= s_indices.Length - first; count++)
            {
                double[] expected = [1, 2, 3, 4, 5];
                for (var i = first; i < first + count; i++)
                {
                    expected[s_indices[i]] += derivatives[i];
                }

                double[] actual = [1, 2, 3, 4, 5];
                runs.Accumulate(actual, s_indices, derivatives.AsSpan(first, count), first);
                Assert.Equal(expected, actual);
            }
        }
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
