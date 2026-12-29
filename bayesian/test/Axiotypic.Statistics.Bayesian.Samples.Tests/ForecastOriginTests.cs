// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class ForecastOriginTests
{
    // What each forecast uses and predicts. The score also needs the two readings that come later.
    private static readonly string[] s_forecast = ["Origin", "Cutoff", "Center", "Method", "First mean", "Second mean"];

    [Fact]
    public async Task BothLanguagesMatchFullRefitsAndUseOnlyInformationAvailableAtTheOrigin()
    {
        var lines = await SampleProgram.OutputAsync("ForecastOrigins.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("ForecastOrigins.fsx"));
        var originals = Rows("original");
        var refits = Rows("full");
        var revisions = Rows("changed");
        for (var i = 0; i < 4; i++)
        {
            var n = 6 + i;
            var original = originals[i];
            var full = refits[i];
            var changed = revisions[i];
            Assert.Equal("fit", full["Method"]);
            Check(original, n, 3.4);
            Check(full, n, 3.4);
            Check(changed, n, 4.0);
            foreach (var column in new[] { "First mean", "Second mean", "Joint log score" })
            {
                var tolerance = column == "Joint log score" ? 0.10 : 0.05;
                Assert.Equal(SampleEstimate.Number(full[column]), SampleEstimate.Number(original[column]), tolerance);
            }

            // Week 9 first enters training at the final origin. Earlier windows can already score it.
            if (n < 9)
            {
                Assert.Equal(s_forecast.Select(column => original[column]), s_forecast.Select(column => changed[column]));
                if (n == 6)
                {
                    Assert.Equal(original["Joint log score"], changed["Joint log score"]);
                }
                else
                {
                    Assert.NotEqual(original["Joint log score"], changed["Joint log score"]);
                }
            }
            else
            {
                Assert.NotEqual(original["First mean"], changed["First mean"]);
            }
        }

        Assert.Contains(originals, row => row["Method"] == "weighted");
        Assert.Contains(originals, row => row["Method"] == "refit");

        IReadOnlyList<IReadOnlyDictionary<string, string>> Rows(string run)
        {
            var rows = new SampleTable(SampleTable.Section(lines, run), "Origin").Rows;
            Assert.Equal(4, rows.Count);
            return rows;
        }
    }

    private static void Check(IReadOnlyDictionary<string, string> row, int n, double ninth)
    {
        double[] y = [-0.3, 0.4, 1.2, 0.2, 0.7, 1.2, 1.2, 1.5, ninth, 1.8, 2.1];
        Assert.Equal($"week{n}", row["Origin"]);
        Assert.Equal(n, SampleEstimate.Number(row["Cutoff"]));
        var center = (n - 1) / 2.0;
        Assert.Equal(center, SampleEstimate.Number(row["Center"]));

        // Centered times sum to zero. The intercept prior and each observation have precision one.
        var variance = 1.0 / (n + 1);
        var mean = y.Take(n).Sum() * variance;
        var first = mean + 0.2 * (n - center);
        var second = first + 0.2;
        Assert.Equal(first, SampleEstimate.Number(row["First mean"]), 0.05);
        Assert.Equal(second, SampleEstimate.Number(row["Second mean"]), 0.05);

        // Both weeks share the unknown intercept. Only the sum direction has extra variance.
        var x = y[n] - first;
        var w = y[n + 1] - second;
        var v = 1 + 2 * variance;
        var exact = -Math.Log(2 * Math.PI) - 0.5 * Math.Log(v) - 0.25 * ((x - w) * (x - w) + (x + w) * (x + w) / v);
        Assert.Equal(exact, SampleEstimate.Number(row["Joint log score"]), 0.10);
    }
}
