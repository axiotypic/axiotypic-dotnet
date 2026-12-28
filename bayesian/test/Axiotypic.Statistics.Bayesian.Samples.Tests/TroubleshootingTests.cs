// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class TroubleshootingTests
{
    [Fact]
    public async Task BothLanguagesKeepTheAttemptsAndTheSameSiteEffect()
    {
        var lines = await SampleProgram.OutputAsync("Troubleshooting.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("Troubleshooting.fsx"));
        Assert.Equal("Start | centered | 70 | NonfiniteDensity | retained 0", lines[0]);
        Assert.Contains("Fixed scale | first effect mean 0.02941", lines);
        Assert.Contains("Laplace approximation | log scale mean -1.10309 | no transitions", lines);

        var attempts = lines.Where(line => line.StartsWith("Attempt |", StringComparison.Ordinal)).ToArray();
        Assert.Equal(["Attempt | centered pilot | 71 | warm-up 150 | draws 400",
            "Attempt | noncentered pilot | 72 | warm-up 150 | draws 400",
            "Attempt | noncentered reporting | 73 | warm-up 500 | draws 1500"], attempts);

        foreach (var attempt in attempts)
        {
            var table = lines.SkipWhile(line => line != attempt).Skip(1)
                .TakeWhile(line => !line.StartsWith("Attempt |", StringComparison.Ordinal)).ToArray();
            Assert.StartsWith("Warm-up | divergences ", table[0], StringComparison.Ordinal);
            var rows = table.Where(line => line.StartsWith("Retained |", StringComparison.Ordinal))
                .Select(line => line.Split('|', StringSplitOptions.TrimEntries)).ToArray();
            Assert.Equal(["0", "1", "2", "3"], rows.Select(row => row[1]));
            foreach (var row in rows)
            {
                Assert.Equal(5 + SampleEstimate.Number(row[3]), SampleEstimate.Number(row[4]), 0.000011);
                if (row[5] == "Divergence")
                {
                    Assert.Contains($"Finding | Divergences | chain {row[1]}", table);
                }
                else
                {
                    Assert.Equal("0", row[2]);
                }
            }
        }

        var report = lines.SkipWhile(line => line != attempts[2]).ToArray();
        Assert.Equal("Sampling | passed | divergences 0", report[2]);
        var effect = Assert.Single(report, line => line.StartsWith("First effect |", StringComparison.Ordinal))
            .Split('|', StringSplitOptions.TrimEntries);
        Assert.Equal("tolerance 0.03 met", effect[3]);
        var error = SampleEstimate.Number(effect[2].Split(' ')[^1]);
        Assert.InRange(error, 0.00001, 0.03);
        Assert.Equal(ReferenceMean(), SampleEstimate.Number(effect[1]), (5 * error) + 0.00003);
    }

    // Integrate over the log scale after marginalizing all four effects. The conditional mean for
    // the first site is its observed residual times the fraction of variance due to the sites.
    private static double ReferenceMean()
    {
        double mass = 0, moment = 0;
        for (var i = -900; i <= 900; i++)
        {
            var z = i / 100.0;
            var between = Math.Exp(2 * (z - 1));
            var variance = 4 + between;
            var density = Math.Exp(-0.5 * (z * z + 0.625 / variance)) / (variance * variance);
            mass += density;
            moment += density * 0.5 * between / variance;
        }

        return moment / mass;
    }
}
