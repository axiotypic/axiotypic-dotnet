// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class BatchForecastTests
{
    [Fact]
    public async Task BothLanguagesReplayTheRecordedBatchesAndMatchTheJointPredictiveProbability()
    {
        var lines = await SampleProgram.OutputAsync("BatchForecasts.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("BatchForecasts.fsx"));
        var rows = lines.Where(line => line.Length > 0).Select(line => line.Split('|', StringSplitOptions.TrimEntries)).ToArray();
        Assert.Equal(9, rows.Length);
        int[] cutoffs = [4, 5, 8];
        string[] methods = ["fit", "weighted", "refit"];
        for (var i = 0; i < cutoffs.Length; i++)
        {
            var original = rows[i];
            var full = rows[i + 3];
            var changed = rows[i + 6];
            Assert.Equal("original", original[0]);
            Assert.Equal("full", full[0]);
            Assert.Equal("changed", changed[0]);
            Assert.Equal(methods[i], original[4]);
            Assert.Equal("fit", full[4]);
            Check(original, cutoffs[i], 8);
            Check(full, cutoffs[i], 8);
            Check(changed, cutoffs[i], 6);
            for (var j = 5; j <= 7; j++)
            {
                Assert.Equal(SampleEstimate.Number(full[j]), SampleEstimate.Number(original[j]), j == 7 ? 0.08 : 0.075);
            }
        }

        // Batch 7 is outside the first window, scored in the second and in training for the third.
        Assert.Equal(rows[0][1..], rows[6][1..]);
        Assert.Equal(rows[1][1..7], rows[7][1..7]);
        Assert.NotEqual(rows[1][7], rows[7][7]);
        Assert.NotEqual(rows[2][5], rows[8][5]);
        Assert.Equal(rows[2][5..], rows[5][5..]);
    }

    private static void Check(string[] row, int cutoff, int seventh)
    {
        Assert.Equal($"batch{cutoff}", row[1]);
        Assert.Equal($"batch{cutoff + 1}", row[2]);
        Assert.Equal($"batch{cutoff + 2}", row[3]);

        // Integrate the two binomial factors against Beta(a, b) using rising factorials.
        // The eleventh batch lies beyond the schedule and is absent from the reference.
        int[] n = [10, 12, 10, 8, 10, 12, 10, 12, 9, 14];
        int[] y = [4, 5, 6, 5, 5, 8, seventh, 10, 6, 9];
        var a = 2 + y[..cutoff].Sum();
        var b = 4 + n[..cutoff].Sum() - a;
        var passes = y[cutoff] + y[cutoff + 1];
        var total = n[cutoff] + n[cutoff + 1];
        var exact = Math.Log(Choose(cutoff) * Choose(cutoff + 1) * Integrated(passes, total));
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal((double)n[cutoff + i] * a / (a + b), SampleEstimate.Number(row[5 + i]), 0.075);
        }

        var score = SampleEstimate.Number(row[7]);
        Assert.True(Math.Abs(score - exact) < 0.08, $"Base seed 72220, {row[1]}, exact {exact}, sampled {score}.");
        if (cutoff == 5 && seventh == 8)
        {
            var independent = Math.Log(Choose(5) * Integrated(y[5], n[5]) * Choose(6) * Integrated(y[6], n[6]));
            Assert.True(Math.Abs(score - independent) > 0.08);
        }

        double Choose(int i) => Product(n[i] - y[i] + 1, y[i]) / Product(1, y[i]);
        double Integrated(int successes, int trials) =>
            Product(a, successes) * Product(b, trials - successes) / Product(a + b, trials);

        static double Product(int start, int count)
        {
            var value = 1.0;
            for (var i = 0; i < count; i++)
            {
                value *= start + i;
            }

            return value;
        }
    }
}
