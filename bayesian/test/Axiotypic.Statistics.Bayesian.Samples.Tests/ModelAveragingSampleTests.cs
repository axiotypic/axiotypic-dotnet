// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Statistics.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class ModelAveragingSampleTests
{
    [Fact]
    public async Task BothLanguagesWeighTheCapAndKeepEachPathInOneModel()
    {
        var lines = await SampleProgram.OutputAsync("ModelAveraging.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("ModelAveraging.fsx"));

        // GrowthAveragingTests integrates these probabilities on a grid and allows the same 0.01 for the simulation.
        Check(SampleTable.Section(lines, "Cap prior from 2.5 to 4.5 cm"), 2.5, 0.5, 0.7281273);
        Check(SampleTable.Section(lines, "Cap prior from 3.5 to 5.5 cm"), 3.5, 0.5, 0.5579436);
    }

    private static void Check(string[] section, double lower, params double[] references)
    {
        // Both tables start with the batches, so the second heading tells them apart.
        var averages = new SampleTable(section, "Batches  P(capped)");
        var paths = new SampleTable(section, "Batches  First path");
        Assert.Equal(["1", "2"], averages.Labels);
        Assert.Equal(["1", "2"], paths.Labels);
        foreach (var batches in averages.Labels)
        {
            var probability = averages.Number(batches, "P(capped)");
            Assert.Equal(references[int.Parse(batches, CultureInfo.InvariantCulture) - 1], probability, 0.01);
            // One path of rounding in the resampling, and the last of six places in the probability.
            Assert.Equal(probability, averages.Number(batches, "Capped paths") / 65536, (1.0 / 65536) + 0.0000005);

            var week5 = paths.Number(batches, "Week 5");
            var week6 = paths.Number(batches, "Week 6");
            if (paths[batches, "First path"] == "linear")
            {
                // The same rate gives both heights. Each is rounded to five places.
                Assert.Equal(6 * week5, 5 * week6, 11 * 0.000005);
            }
            else
            {
                Assert.InRange(week6, lower, lower + 2);
                Assert.True(week5 <= week6);
            }
        }
    }
}
