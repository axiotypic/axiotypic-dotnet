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
        var rows = lines.Where(line => line.Length > 0).Select(line => line.Split('|', StringSplitOptions.TrimEntries)).ToArray();
        Assert.Equal(12, rows.Length);
        for (var i = 0; i < 4; i++)
        {
            var n = 6 + i;
            var original = rows[i];
            var full = rows[i + 4];
            var changed = rows[i + 8];
            Assert.Equal("original", original[0]);
            Assert.Equal("full", full[0]);
            Assert.Equal("changed", changed[0]);
            Assert.Equal("fit", full[4]);
            Check(original, n, 3.4);
            Check(full, n, 3.4);
            Check(changed, n, 4.0);
            for (var column = 5; column <= 7; column++)
            {
                var tolerance = column == 7 ? 0.10 : 0.05;
                Assert.Equal(SampleEstimate.Number(full[column]), SampleEstimate.Number(original[column]), tolerance);
            }

            // Week 9 first enters training at the final origin. Earlier windows can already score it.
            if (n < 9)
            {
                Assert.Equal(original[1..7], changed[1..7]);
                if (n == 6)
                {
                    Assert.Equal(original[7], changed[7]);
                }
                else
                {
                    Assert.NotEqual(original[7], changed[7]);
                }
            }
            else
            {
                Assert.NotEqual(original[5], changed[5]);
            }
        }

        Assert.Contains(rows[..4], row => row[4] == "weighted");
        Assert.Contains(rows[..4], row => row[4] == "refit");
    }

    private static void Check(string[] row, int n, double ninth)
    {
        double[] y = [-0.3, 0.4, 1.2, 0.2, 0.7, 1.2, 1.2, 1.5, ninth, 1.8, 2.1];
        Assert.Equal($"week{n}", row[1]);
        Assert.Equal(n, SampleEstimate.Number(row[2]));
        var center = (n - 1) / 2.0;
        Assert.Equal(center, SampleEstimate.Number(row[3]));

        // Centered times sum to zero. The intercept prior and each observation have precision one.
        var variance = 1.0 / (n + 1);
        var mean = y.Take(n).Sum() * variance;
        var first = mean + 0.2 * (n - center);
        var second = first + 0.2;
        Assert.Equal(first, SampleEstimate.Number(row[5]), 0.05);
        Assert.Equal(second, SampleEstimate.Number(row[6]), 0.05);

        // Both weeks share the unknown intercept. Only the sum direction has extra variance.
        var x = y[n] - first;
        var w = y[n + 1] - second;
        var v = 1 + 2 * variance;
        var exact = -Math.Log(2 * Math.PI) - 0.5 * Math.Log(v) - 0.25 * ((x - w) * (x - w) + (x + w) * (x + w) / v);
        Assert.Equal(exact, SampleEstimate.Number(row[7]), 0.10);
    }
}
