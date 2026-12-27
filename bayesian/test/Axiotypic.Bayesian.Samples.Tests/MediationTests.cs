// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class MediationTests
{
    [Fact]
    public async Task BothLanguagesRecoverTheTotalAndControlledChanges()
    {
        var lines = await SampleProgram.OutputAsync("Axiotypic.Bayesian.Samples.Mediation");
        Assert.Equal(lines, await SampleProgram.OutputAsync("Axiotypic.Bayesian.Samples.Mediation.FSharp"));
        Assert.StartsWith("0 divergences", lines[0], StringComparison.Ordinal);
        Assert.InRange(SampleEstimate.Number(lines[0].Split(' ')[^1]), 0.95, 1.05);

        // With centered predictors and N(0, 4) priors, the posterior mean of b is 8 / (8 + 1/4).
        // For (d, e), solve ([8, 8; 8, 20] + I/16) * [d, e] = [12, 36]. The two regressions
        // have independent posteriors. Their mean total change is -0.483 + 1.987 * 0.970.
        // Allow six standard errors for 500 effective draws (posterior SDs about 0.71 and 0.23).
        var responds = Numbers(lines[2]);
        var held = Numbers(lines[3]);
        Assert.Equal(1.444, responds[2], 0.20);
        Assert.Equal(-0.483, held[2], 0.07);
        // At A = 0 the intercepts average zero. Setting M to 1 adds e to the outcome.
        Assert.Equal(0, responds[0], 0.20);
        Assert.Equal(1.987, held[0], 0.10);
    }

    private static double[] Numbers(string line) =>
        [.. line.Split(' ', StringSplitOptions.RemoveEmptyEntries).TakeLast(3).Select(SampleEstimate.Number)];
}
