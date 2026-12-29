// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class GlobeSampleTests
{
    [Fact]
    public async Task BothLanguagesPredictTheNextNineTosses()
    {
        var lines = await SampleProgram.OutputAsync("Globe.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("Globe.fsx"));
        Assert.Equal("Divergences: 0", lines[0]);
        Assert.InRange(SampleTable.Value(lines, "R-hat: "), 0.95, 1.05);
        Assert.True(SampleTable.Value(lines, "Bulk ESS: ") > 400);
        Assert.Equal(7d / 11, SampleTable.Value(lines, "Mean probability of water: "), 0.02);

        // Before the observation, counts 0 through 9 are equally likely. After it, p has a Beta(7, 4) distribution.
        var hits = new SampleTable(lines, "Hits");
        Assert.Equal(["Prior", "Expected", "Simulated"], hits.Labels);
        CheckCounts(hits, "Prior", 4.5, 8.25, 0.25);
        CheckCounts(hits, "Expected", 63d / 11, 189d / 121, 0.25);
        CheckCounts(hits, "Simulated", 63d / 11, 420d / 121, 0.35);

        var statistics = new SampleTable(lines, "Statistic");
        Assert.Equal(["Above 0.5", "Median", "SD"], statistics.Labels);
        Assert.Equal(0.01, SampleTable.Value(lines, "Tolerance for the Monte Carlo standard error: "));
        // P(p > 0.5) is the probability of at most six successes in ten fair trials.
        CheckPrecision(statistics, "Above 0.5", 848d / 1024);
        // Solving the integrated Beta(7, 4) density x^7 (120 - 315x + 280x^2 - 84x^3) = 0.5 by bisection.
        CheckPrecision(statistics, "Median", 0.64490003208751);
        CheckPrecision(statistics, "SD", Math.Sqrt(28d / (121 * 12)));
    }

    private static void CheckPrecision(SampleTable table, string label, double expected)
    {
        Assert.Equal(expected, table.Number(label, "Estimate"), 0.03);
        var error = table.Number(label, "MCSE");
        Assert.InRange(error, 0.0001, 0.03);
        Assert.True(table.Number(label, "ESS") > 100);
        // The displayed error is rounded to four places.
        if (error != 0.01)
        {
            Assert.Equal(error < 0.01 ? "yes" : "no", table[label, "Within tolerance"]);
        }
    }

    private static void CheckCounts(SampleTable table, string label, double mean, double variance, double varianceTolerance)
    {
        Assert.Equal(mean, table.Number(label, "Mean"), 0.2);
        Assert.Equal(variance, table.Number(label, "Variance"), varianceTolerance);
    }
}
