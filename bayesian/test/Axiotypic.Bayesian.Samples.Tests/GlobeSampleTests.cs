// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian.Samples;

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
