// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class ForecastOriginTests
{
    [Fact]
    public async Task BothLanguagesMatchFullRefitsAndUseOnlyInformationAvailableAtTheOrigin()
    {
        var lines = await SampleProgram.OutputAsync("ForecastOrigins.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("ForecastOrigins.fsx"));
        var original = Forecasts("Original data");
        var full = Forecasts("Full fits at every origin");
        var changed = Forecasts("Changed week 9");
        for (var n = 6; n <= 9; n++)
        {
            var origin = $"week{n}";
            Assert.Equal("fit", full[origin, "Method"]);
            Check(original, n, 3.4);
            Check(full, n, 3.4);
            Check(changed, n, 4.0);
            Assert.Equal(full.Number(origin, "Mean +1"), original.Number(origin, "Mean +1"), 0.05);
            Assert.Equal(full.Number(origin, "Mean +2"), original.Number(origin, "Mean +2"), 0.05);
            Assert.Equal(full.Number(origin, "Joint log score"), original.Number(origin, "Joint log score"), 0.10);

            // Week 9 first enters training at the final origin. Earlier windows can already score it.
            if (n < 9)
            {
                Assert.Equal(original[origin, "Method"], changed[origin, "Method"]);
                Assert.Equal(original[origin, "Mean +1"], changed[origin, "Mean +1"]);
                Assert.Equal(original[origin, "Mean +2"], changed[origin, "Mean +2"]);
                if (n == 6)
                {
                    Assert.Equal(original[origin, "Joint log score"], changed[origin, "Joint log score"]);
                }
                else
                {
                    Assert.NotEqual(original[origin, "Joint log score"], changed[origin, "Joint log score"]);
                }
            }
            else
            {
                Assert.NotEqual(original[origin, "Mean +1"], changed[origin, "Mean +1"]);
            }
        }

        Assert.Contains(original.Labels, origin => original[origin, "Method"] == "weighted");
        Assert.Contains(original.Labels, origin => original[origin, "Method"] == "refit");

        SampleTable Forecasts(string heading)
        {
            var table = new SampleTable(SampleTable.Section(lines, heading), "Origin");
            Assert.Equal(["week6", "week7", "week8", "week9"], table.Labels);
            return table;
        }
    }

    private static void Check(SampleTable table, int n, double ninth)
    {
        double[] y = [-0.3, 0.4, 1.2, 0.2, 0.7, 1.2, 1.2, 1.5, ninth, 1.8, 2.1];
        var origin = $"week{n}";
        Assert.Equal(n, table.Number(origin, "Training rows"));
        var center = (n - 1) / 2.0;
        Assert.Equal(center, table.Number(origin, "Time center"));

        // Centered times sum to zero. The intercept prior and each observation have precision one.
        var variance = 1.0 / (n + 1);
        var mean = y.Take(n).Sum() * variance;
        var first = mean + 0.2 * (n - center);
        var second = first + 0.2;
        Assert.Equal(first, table.Number(origin, "Mean +1"), 0.05);
        Assert.Equal(second, table.Number(origin, "Mean +2"), 0.05);

        // Both weeks share the unknown intercept. Only the sum direction has extra variance.
        var x = y[n] - first;
        var w = y[n + 1] - second;
        var v = 1 + 2 * variance;
        var exact = -Math.Log(2 * Math.PI) - 0.5 * Math.Log(v) - 0.25 * ((x - w) * (x - w) + (x + w) * (x + w) / v);
        Assert.Equal(exact, table.Number(origin, "Joint log score"), 0.10);
    }
}
