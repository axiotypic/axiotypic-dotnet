// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples;

/// <summary>ReferenceValues/README.md gives the independent integrals and tolerances.</summary>
[Trait("Tier", "Functional")]
public sealed class CustomDistributionTests
{
    private const string CSharp = "CustomDistribution.cs";
    private const string FSharp = "CustomDistribution.fsx";

    [Fact]
    public async Task BothLanguagesPrintTheSamePredictionsAndScores()
    {
        var lines = await SampleProgram.OutputAsync(CSharp);
        Assert.Equal(lines, await SampleProgram.OutputAsync(FSharp));
    }

    [Fact]
    public async Task MeasurementNoiseWidensThePredictionForOneReading()
    {
        var lines = await SampleProgram.OutputAsync(CSharp);
        Assert.StartsWith("0 divergences", lines[0], StringComparison.Ordinal);
        Assert.InRange(SampleEstimate.Number(lines[0].Split(' ')[^1]), 0.95, 1.05);
        Assert.Equal(1, SampleEstimate.Number(lines[1].Split(' ')[^1]), 0.05);
        Assert.Equal(0.9302, SampleEstimate.Number(lines[2].Split(' ')[^1]), 0.06);

        var expected = Fields(lines[4]);
        var simulated = Fields(lines[5]);
        Assert.Equal("Expected", expected[0]);
        Assert.Equal(0.9815, SampleEstimate.Number(expected[1]), 0.07);
        Assert.Equal(0.2725, SampleEstimate.Number(expected[2]), 0.05);
        Assert.Equal("Simulated", simulated[0]);
        Assert.Equal(0.9815, SampleEstimate.Number(simulated[1]), 0.12);
        Assert.Equal(0.9927, SampleEstimate.Number(simulated[2]), 0.10);
    }

    [Fact]
    public async Task EachReadingHasItsOwnNormalizedLogScore()
    {
        var lines = await SampleProgram.OutputAsync(FSharp);
        double[] errors = [-0.5, 0, 0.25, 0.5, 0.75, 1, 1, 1.25, 1.5, 1.75, 2, 2.5];
        double[] scores = [-2.6046, -1.5727, -1.2578, -1.0459, -0.9253, -0.8894,
            -0.8894, -0.9364, -1.0682, -1.2912, -1.6172, -2.6717];
        var sum = 0.0;
        for (var i = 0; i < scores.Length; i++)
        {
            var row = Fields(lines[7 + i]);
            Assert.Equal(i + 1, SampleEstimate.Number(row[0]));
            Assert.Equal(errors[i], SampleEstimate.Number(row[1]));
            var score = SampleEstimate.Number(row[2]);
            Assert.Equal(scores[i], score, 0.30);
            sum += score;
        }

        var total = Fields(lines[7 + scores.Length]);
        Assert.Equal("Total", total[0]);
        var elpd = SampleEstimate.Number(total[4].TrimEnd(','));
        Assert.Equal(-16.7696, elpd, 0.80);
        // Each row and the sum are rounded to four decimal places.
        Assert.Equal(sum, elpd, (scores.Length + 1) * 0.00005);
    }

    private static string[] Fields(string line) => line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
}
