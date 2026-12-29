// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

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
        Assert.InRange(SampleTable.Value(lines, "0 divergences, highest rank-normalized R-hat "), 0.95, 1.05);
        var noise = new SampleTable(lines, "Stage");
        Assert.Equal(1, noise.Number("Prior", "Mean noise SD"), 0.05);
        Assert.Equal(0.9302, noise.Number("Posterior", "Mean noise SD"), 0.06);

        var predictions = new SampleTable(lines, "Prediction");
        Assert.Equal(0.9815, predictions.Number("Expected", "Mean"), 0.07);
        Assert.Equal(0.2725, predictions.Number("Expected", "SD"), 0.05);
        Assert.Equal(0.9815, predictions.Number("Simulated", "Mean"), 0.12);
        Assert.Equal(0.9927, predictions.Number("Simulated", "SD"), 0.10);
    }

    [Fact]
    public async Task EachReadingHasItsOwnNormalizedLogScore()
    {
        var lines = await SampleProgram.OutputAsync(FSharp);
        double[] errors = [-0.5, 0, 0.25, 0.5, 0.75, 1, 1, 1.25, 1.5, 1.75, 2, 2.5];
        double[] scores = [-2.6046, -1.5727, -1.2578, -1.0459, -0.9253, -0.8894,
            -0.8894, -0.9364, -1.0682, -1.2912, -1.6172, -2.6717];
        var readings = new SampleTable(lines, "Reading");
        var sum = 0.0;
        for (var i = 0; i < scores.Length; i++)
        {
            var row = (i + 1).ToString(CultureInfo.InvariantCulture);
            Assert.Equal(errors[i], readings.Number(row, "Error"));
            var score = readings.Number(row, "LOO log score");
            Assert.Equal(scores[i], score, 0.30);
            sum += score;
        }

        var elpd = new SampleTable(lines, "Criterion").Number("PSIS-LOO", "ELPD");
        Assert.Equal(-16.7696, elpd, 0.80);
        // Each reading has four decimal places and the total has five.
        Assert.Equal(sum, elpd, scores.Length * 0.00005 + 0.000005);
    }
}
