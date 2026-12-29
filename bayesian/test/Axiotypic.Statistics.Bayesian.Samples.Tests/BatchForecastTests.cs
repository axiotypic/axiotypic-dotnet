// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class BatchForecastTests
{
    // What each forecast uses and predicts. The score also needs the two counts that come later.
    private static readonly string[] s_forecast = ["Origin", "First", "Second", "Method", "First mean", "Second mean"];
    private static readonly string[] s_results = ["First mean", "Second mean", "Joint log score"];

    [Fact]
    public async Task BothLanguagesReplayTheRecordedBatchesAndMatchTheJointPredictiveProbability()
    {
        var lines = await SampleProgram.OutputAsync("BatchForecasts.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("BatchForecasts.fsx"));
        var originals = Rows("original");
        var refits = Rows("full");
        var revisions = Rows("changed");
        int[] cutoffs = [4, 5, 8];
        string[] methods = ["fit", "weighted", "refit"];
        for (var i = 0; i < cutoffs.Length; i++)
        {
            var original = originals[i];
            var full = refits[i];
            var changed = revisions[i];
            Assert.Equal(methods[i], original["Method"]);
            Assert.Equal("fit", full["Method"]);
            Check(original, cutoffs[i], 8);
            Check(full, cutoffs[i], 8);
            Check(changed, cutoffs[i], 6);
            foreach (var column in s_results)
            {
                var tolerance = column == "Joint log score" ? 0.08 : 0.075;
                Assert.Equal(SampleEstimate.Number(full[column]), SampleEstimate.Number(original[column]), tolerance);
            }
        }

        // Batch 7 is outside the first window, scored in the second and in training for the third.
        Assert.Equal(originals[0], revisions[0]);
        Assert.Equal(Cells(originals[1], s_forecast), Cells(revisions[1], s_forecast));
        Assert.NotEqual(originals[1]["Joint log score"], revisions[1]["Joint log score"]);
        Assert.NotEqual(originals[2]["First mean"], revisions[2]["First mean"]);
        Assert.Equal(Cells(originals[2], s_results), Cells(refits[2], s_results));

        IReadOnlyList<IReadOnlyDictionary<string, string>> Rows(string run)
        {
            var rows = new SampleTable(SampleTable.Section(lines, run), "Origin").Rows;
            Assert.Equal(3, rows.Count);
            return rows;
        }

        static IEnumerable<string> Cells(IReadOnlyDictionary<string, string> row, string[] columns) => columns.Select(column => row[column]);
    }

    private static void Check(IReadOnlyDictionary<string, string> row, int cutoff, int seventh)
    {
        Assert.Equal($"batch{cutoff}", row["Origin"]);
        Assert.Equal($"batch{cutoff + 1}", row["First"]);
        Assert.Equal($"batch{cutoff + 2}", row["Second"]);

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
            Assert.Equal((double)n[cutoff + i] * a / (a + b), SampleEstimate.Number(row[i == 0 ? "First mean" : "Second mean"]), 0.075);
        }

        var score = SampleEstimate.Number(row["Joint log score"]);
        Assert.True(Math.Abs(score - exact) < 0.08, $"Base seed 72220, {row["Origin"]}, exact {exact}, sampled {score}.");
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
