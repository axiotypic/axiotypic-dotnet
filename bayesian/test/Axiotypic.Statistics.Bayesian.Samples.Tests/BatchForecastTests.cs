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
        var original = Forecasts("Original data");
        var full = Forecasts("Full fits at every origin");
        var changed = Forecasts("Changed batch 7");
        int[] cutoffs = [4, 5, 8];
        string[] methods = ["fit", "weighted", "refit"];
        for (var i = 0; i < cutoffs.Length; i++)
        {
            var origin = $"batch{cutoffs[i]}";
            Assert.Equal(methods[i], original[origin, "Method"]);
            Assert.Equal("fit", full[origin, "Method"]);
            Check(original, cutoffs[i], 8);
            Check(full, cutoffs[i], 8);
            Check(changed, cutoffs[i], 6);
            Assert.Equal(full.Number(origin, "Mean +1"), original.Number(origin, "Mean +1"), 0.075);
            Assert.Equal(full.Number(origin, "Mean +2"), original.Number(origin, "Mean +2"), 0.075);
            Assert.Equal(full.Number(origin, "Joint log probability"), original.Number(origin, "Joint log probability"), 0.08);
        }

        // Batch 7 is outside the first window, scored in the second and in training for the third.
        foreach (var origin in new[] { "batch4", "batch5" })
        {
            Assert.Equal(original[origin, "Method"], changed[origin, "Method"]);
            Assert.Equal(original[origin, "Mean +1"], changed[origin, "Mean +1"]);
            Assert.Equal(original[origin, "Mean +2"], changed[origin, "Mean +2"]);
        }

        Assert.Equal(original["batch4", "Joint log probability"], changed["batch4", "Joint log probability"]);
        Assert.NotEqual(original["batch5", "Joint log probability"], changed["batch5", "Joint log probability"]);
        Assert.NotEqual(original["batch8", "Mean +1"], changed["batch8", "Mean +1"]);
        Assert.Equal(original["batch8", "Mean +1"], full["batch8", "Mean +1"]);
        Assert.Equal(original["batch8", "Mean +2"], full["batch8", "Mean +2"]);
        Assert.Equal(original["batch8", "Joint log probability"], full["batch8", "Joint log probability"]);

        SampleTable Forecasts(string heading)
        {
            var table = new SampleTable(SampleTable.Section(lines, heading), "Origin");
            Assert.Equal(["batch4", "batch5", "batch8"], table.Labels);
            return table;
        }
    }

    private static void Check(SampleTable table, int cutoff, int seventh)
    {
        var origin = $"batch{cutoff}";
        Assert.Equal($"batch{cutoff + 1}", table[origin, "Batch +1"]);
        Assert.Equal($"batch{cutoff + 2}", table[origin, "Batch +2"]);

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
            Assert.Equal((double)n[cutoff + i] * a / (a + b), table.Number(origin, $"Mean +{i + 1}"), 0.075);
        }

        var score = table.Number(origin, "Joint log probability");
        Assert.True(Math.Abs(score - exact) < 0.08, $"Base seed 72220, {origin}, exact {exact}, sampled {score}.");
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
