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
        Assert.Contains("Centered start with seed 70: NonfiniteDensity. Retained draws: 0.", lines);
        Assert.Contains("First effect mean with fixed scale: 0.02941", lines);
        Assert.Contains("Laplace approximation without transitions, log scale mean: -1.10309", lines);

        var attempts = lines.Where(line => line.StartsWith("Attempt: ", StringComparison.Ordinal)).ToArray();
        Assert.Equal(["Attempt: centered pilot", "Attempt: noncentered pilot", "Attempt: noncentered reporting"], attempts);
        var pilot = SampleTable.Section(lines, attempts[0]);
        Assert.Contains(pilot, line => line.StartsWith("Warning: ", StringComparison.Ordinal));
        CheckAttempt(pilot, "Seed 71, 150 warm-up steps and 400 draws per chain.");
        CheckAttempt(SampleTable.Section(lines, attempts[1]), "Seed 72, 150 warm-up steps and 400 draws per chain.");
        var report = SampleTable.Section(lines, attempts[2]);
        CheckAttempt(report, "Seed 73, 500 warm-up steps and 1500 draws per chain.");
        Assert.Contains("Retained divergences: 0", report);
        Assert.Contains(report, line => line.StartsWith("Every sampling check ran and found no problem.", StringComparison.Ordinal));
        Assert.Contains("Tolerance 0.03 met.", report);
        var error = SampleTable.Value(report, "Mean MCSE: ");
        Assert.InRange(error, 0.00001, 0.03);
        Assert.Equal(ReferenceMean(), SampleTable.Value(report, "First effect mean: "), (5 * error) + 0.00003);
    }

    private static void CheckAttempt(string[] section, string settings)
    {
        Assert.Contains(settings, section);
        Assert.True(SampleTable.Value(section, "Warm-up divergences: ") >= 0);
        var rows = new SampleTable(section, "Chain");
        Assert.Equal(["0", "1", "2", "3"], rows.Labels);
        foreach (var chain in rows.Labels)
        {
            Assert.Equal(5 + rows.Number(chain, "Effect"), rows.Number(chain, "Response"), 0.000011);
            if (rows[chain, "Termination"] == "Divergence")
            {
                Assert.Contains(section, line => line.StartsWith($"Warning: Chain {chain}: divergences ", StringComparison.Ordinal));
            }
            else
            {
                Assert.Equal("0", rows[chain, "Draw"]);
            }
        }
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
