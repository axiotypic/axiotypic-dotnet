// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Forecasting;

public sealed class NileTests
{
    private static JsonElement Reference()
    {
        var json = Environment.GetEnvironmentVariable("AXIOTYPIC_NILE_REFERENCE")
            ?? throw new InvalidOperationException("Run ReferenceValues/LocalLevel/CheckNile.cs to supply the Nile reference.");
        var reference = JsonElement.Parse(json);
        Assert.Equal("0.14.6", reference.GetProperty("version").GetString());
        return reference;
    }

    [Fact(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    public void TheFixedVarianceLikelihoodAgreesWithTheExactDiffuseReference()
    {
        var reference = Reference();
        var readings = ReferenceFile.Doubles(reference.GetProperty("readings"));
        Assert.Equal(100, readings.Length);
        var expected = reference.GetProperty("likelihood").GetDouble();
        Assert.Equal(-633.4645636488787, expected, 1e-9);

        var method = Forecasters.LocalLevel(levelVariance: 1469.1, measurementVariance: 15099);
        var fit = Assert.IsType<LocalLevelModel>(method.Fit(readings));
        Assert.Equal(expected, fit.LogLikelihood, 1e-9);
        Assert.Equal(-633.4646, fit.LogLikelihood, 0.00005);
    }

    [Fact(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    public void TheEstimatedVariancesMaximizeTheExactDiffuseLikelihood()
    {
        var reference = Reference();
        var readings = ReferenceFile.Doubles(reference.GetProperty("readings"));
        Assert.Equal(100, readings.Length);
        var estimate = LocalLevelEstimation.Fit(readings);
        var fits = reference.GetProperty("fits");
        Assert.Equal(3, fits.GetArrayLength());
        foreach (var fit in fits.EnumerateArray())
        {
            // statsmodels reports measurement variance first.
            var pair = ReferenceFile.Doubles(fit.GetProperty("variances"));
            Assert.Equal(15098.51832409628, pair[0], 1e-7);
            Assert.Equal(1469.176360309515, pair[1], 1e-7);
            Assert.Equal(pair[0], estimate.MeasurementVariance, 1e-8 + 1e-7 * pair[0]);
            Assert.Equal(pair[1], estimate.LevelVariance, 1e-8 + 1e-7 * pair[1]);
            var expected = fit.GetProperty("likelihood").GetDouble();
            Assert.Equal(-633.464563636246, expected, 1e-9);
            Assert.Equal(expected, estimate.Model.LogLikelihood, 1e-9);
        }

        Assert.True(estimate.Model.LogLikelihood - reference.GetProperty("likelihood").GetDouble() > 1e-8);
        var batch = LevelDifferences.Solve(readings, estimate.LevelVariance, estimate.MeasurementVariance);
        Assert.Equal(0, estimate.MeasurementVariance * batch.NoiseScore, 1e-5);
        Assert.Equal(0, estimate.LevelVariance * batch.ChangeScore, 1e-5);
    }
}
