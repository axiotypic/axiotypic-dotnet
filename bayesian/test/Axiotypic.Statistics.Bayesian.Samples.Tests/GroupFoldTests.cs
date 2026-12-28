// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class GroupFoldTests
{
    [Fact]
    public async Task BothProgramsScoreTwoNewParticipantsSeparatelyInEachFold()
    {
        var lines = await SampleProgram.OutputAsync("GroupFolds.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("GroupFolds.fsx"));
        double[] y = [-0.8, -0.4, 0.1, 0.5, -0.6, 0.2, 0.9, 0.3, -0.1, 0.3, 0.5, -0.3];
        Assert.Equal(6, lines.Count(line => line.Length > 0));

        // The four training means have variance 0.6² + 1/2 about the population mean.
        const double variance = 0.36 + 0.5;
        const double posteriorVariance = 1 / (1 + 4 / variance);
        const double v = 1 + 2 * (0.36 + posteriorVariance);
        for (var i = 0; i < 6; i++)
        {
            var fold = i / 2;
            var fields = lines[i].Split('|', StringSplitOptions.TrimEntries);
            Assert.Equal($"Fold {10 * (fold + 1)}", fields[0]);
            Assert.Equal($"participant {i}", fields[1]);
            var center = posteriorVariance * y.Where((_, row) => row / 4 != fold).Sum() / (2 * variance);
            var x = y[2 * i] - center;
            var w = y[2 * i + 1] - center;
            var exact = -Math.Log(2 * Math.PI) - 0.5 * Math.Log(v) - 0.25 * ((x - w) * (x - w) + (x + w) * (x + w) / v);
            var score = SampleEstimate.Number(fields[2]);
            Assert.True(Math.Abs(exact - score) < 0.06, $"Fold {fold}, participant {i}, exact {exact}, sampled {score}.");
        }
    }
}
