// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class ModelAveragingProgramTests
{
    [Fact]
    public async Task BothLanguagesShowTheSameTwoBatchesForEachCapPrior()
    {
        var lines = await SampleProgram.OutputAsync("ModelAveraging.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("ModelAveraging.fsx"));
        var lower = new SampleTable(SampleTable.Section(lines, "Cap prior from 2.5 to 4.5 cm"), "Batches");
        var higher = new SampleTable(SampleTable.Section(lines, "Cap prior from 3.5 to 5.5 cm"), "Batches");
        Assert.Equal(["1", "2"], lower.Labels);
        Assert.Equal(["1", "2"], higher.Labels);

        // The first two readings cannot distinguish the models, but the cap changes their forecasts.
        Check(lower, "1", 0.5, 4.247, 4.751);
        Check(higher, "1", 0.5, 4.678, 5.242);
        Check(lower, "2", 0.7281273, 3.640, 3.888);
        Check(higher, "2", 0.5579436, 4.269, 4.781);
        Assert.Equal("linear", lower["1", "First model"]);
        Assert.Equal("capped", lower["2", "First model"]);
        Assert.Equal("2.57588", lower["2", "First week 5"]);
        Assert.Equal(lower["2", "First week 5"], lower["2", "First week 6"]);
        Assert.Equal("0.004382", lower["2", "Linear SE"]);
        Assert.Equal("0.003835", lower["2", "Capped SE"]);
    }

    private static void Check(SampleTable table, string row, double quadrature, double week5, double week6)
    {
        var probability = table.Number(row, "P(capped)");
        Assert.Equal(quadrature, probability, 0.01);
        // The probability has six decimal places and each path changes the fraction by 1/65536.
        Assert.Equal(probability, table.Number(row, "Capped paths") / 65536, 1.0 / 65536 + 0.0000005);
        Assert.InRange(table.Number(row, "Linear SE"), 0, 0.005);
        Assert.InRange(table.Number(row, "Capped SE"), 0, 0.005);
        Assert.Equal(week5, table.Number(row, "Mean week 5"), 0.0005);
        Assert.Equal(week6, table.Number(row, "Mean week 6"), 0.0005);
    }
}
