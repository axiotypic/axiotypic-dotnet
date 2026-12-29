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
        Assert.Equal("Divergences 0", lines[0]);
        Assert.InRange(Value(lines, "R-hat"), 0.95, 1.05);
        Assert.True(Value(lines, "Bulk ESS") > 400);
        Assert.Equal(7d / 11, Value(lines, "Mean probability of water"), 0.02);

        // Before the observation, counts 0 through 9 are equally likely. After it, p has a Beta(7, 4) distribution.
        CheckCounts(lines[5], "Prior", 4.5, 8.25, 0.25);
        CheckCounts(lines[6], "Expected", 63d / 11, 189d / 121, 0.25);
        CheckCounts(lines[7], "Simulated", 63d / 11, 420d / 121, 0.35);

        // P(p > 0.5) is the probability of at most six successes in ten fair trials.
        CheckPrecision(lines[9], "Above 0.5", 848d / 1024);
        // Solving the integrated Beta(7, 4) density x^7 (120 - 315x + 280x^2 - 84x^3) = 0.5 by bisection.
        CheckPrecision(lines[10], "Median", 0.64490003208751);
        CheckPrecision(lines[11], "SD", Math.Sqrt(28d / (121 * 12)));
    }

    private static void CheckPrecision(string line, string label, double expected)
    {
        Assert.StartsWith(label, line, StringComparison.Ordinal);
        var fields = line[label.Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(expected, SampleEstimate.Number(fields[0]), 0.03);
        var error = SampleEstimate.Number(fields[1]);
        Assert.InRange(error, 0.0001, 0.03);
        Assert.True(SampleEstimate.Number(fields[2]) > 100);
        // The displayed error is rounded to four places.
        if (error != 0.01)
        {
            Assert.Equal(error < 0.01 ? "yes" : "no", fields[3]);
        }
    }

    private static double Value(string[] lines, string label)
    {
        var line = lines.Single(line => line.StartsWith(label + " ", StringComparison.Ordinal));
        return SampleEstimate.Number(line[(label.Length + 1)..]);
    }

    private static void CheckCounts(string line, string label, double mean, double variance, double varianceTolerance)
    {
        var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(label, fields[0]);
        Assert.Equal(mean, SampleEstimate.Number(fields[1]), 0.2);
        Assert.Equal(variance, SampleEstimate.Number(fields[2]), varianceTolerance);
    }
}
