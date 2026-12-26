// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian.Samples;

/// <summary>Checks the log odds, expected score and score of a new child separately.</summary>
[Trait("Tier", "Functional")]
public sealed class GrowthCurveTests
{
    [Theory]
    [InlineData("Axiotypic.Bayesian.Samples.GrowthCurve")]
    [InlineData("Axiotypic.Bayesian.Samples.GrowthCurve.FSharp")]
    public async Task PredictionsAgreeWithNetMCAndTheScoreDistribution(string sample)
    {
        // The 28-wave model can take more than two minutes on the CI runner without SIMD.
        var lines = await SampleProgram.OutputAsync(sample, TimeSpan.FromMinutes(10));
        Assert.Equal(2 + (7 * 4) + 1, lines.Length);
        var diagnostics = lines[0].Split(' ');
        Assert.InRange(SampleEstimate.Number(diagnostics[4].TrimEnd(',')), 0.95, 1.05);
        for (var i = 0; i < 7; i++)
        {
            var index = 2 + (4 * i);
            var heading = lines[index].Split(' ');
            var age = 24 + (12 * i);
            Assert.Equal((double)age, SampleEstimate.Number(heading[0]));
            var predictiveSd = SampleEstimate.Number(heading[^1]);
            var curve = SampleEstimate.Read(lines[index + 1], "logOdds");
            var expected = SampleEstimate.Read(lines[index + 2], "expected");
            var simulated = SampleEstimate.Read(lines[index + 3], "simulated");

            // The link preserves quantiles. Allow for rounding and interpolation between neighboring draws.
            Assert.Equal(Score(curve.Lower), expected.Lower, 0.002);
            Assert.Equal(Score(curve.Upper), expected.Upper, 0.002);
            Assert.InRange(Score(curve.Mean), expected.Lower, expected.Upper);
            if (age == 60)
            {
                expected.CheckNetMC(25.3, 23.6, 27.0);
                var margin = (2.12 * SampleEstimate.MeanMargin(23.6, 27.0)) + 0.051;
                Assert.Equal(23.6, Score(curve.Lower), margin);
                Assert.Equal(27.0, Score(curve.Upper), margin);
            }

            var error = (5 * predictiveSd / Math.Sqrt(4000)) + 0.001;
            Assert.Equal(expected.Mean, simulated.Mean, error);
            Assert.Equal(predictiveSd, simulated.Sd, error);
            Assert.InRange(simulated.Lower, 0, expected.Lower);
            Assert.InRange(simulated.Upper, expected.Upper, 60);
            Assert.True(simulated.Sd > expected.Sd);
        }

        Assert.Equal("Same answers from the saved file: True", lines[^1]);
    }

    private static double Score(double logOdds) => 60 / (1 + Math.Exp(-logOdds));
}
