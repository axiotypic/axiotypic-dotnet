// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Forecasting;

public sealed class NileTests
{
    [Fact(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    public void TheFixedVarianceLikelihoodAgreesWithTheExactDiffuseReference()
    {
        var json = Environment.GetEnvironmentVariable("AXIOTYPIC_NILE_REFERENCE")
            ?? throw new InvalidOperationException("Run ReferenceValues/LocalLevel/CheckNile.cs to supply the Nile reference.");
        var reference = JsonElement.Parse(json);
        Assert.Equal("0.14.6", reference.GetProperty("version").GetString());
        var readings = ReferenceFile.Doubles(reference.GetProperty("readings"));
        Assert.Equal(100, readings.Length);
        var expected = reference.GetProperty("likelihood").GetDouble();
        Assert.Equal(-633.4645636488787, expected, 1e-9);

        var method = Forecasters.LocalLevel(levelVariance: 1469.1, measurementVariance: 15099);
        var fit = Assert.IsType<LocalLevelModel>(method.Fit(readings));
        Assert.Equal(expected, fit.LogLikelihood, 1e-9);
        Assert.Equal(-633.4646, fit.LogLikelihood, 0.00005);
    }
}
