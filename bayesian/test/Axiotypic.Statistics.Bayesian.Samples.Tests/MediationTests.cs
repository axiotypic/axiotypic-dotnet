// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class MediationTests
{
    [Fact]
    public async Task BothLanguagesRecoverTheTotalAndControlledChanges()
    {
        var lines = await SampleProgram.OutputAsync("Mediation.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("Mediation.fsx"));
        Assert.InRange(SampleTable.Value(lines, "0 divergences, highest R-hat "), 0.95, 1.05);

        // With centered predictors and N(0, 4) priors, the posterior mean of b is 8 / (8 + 1/4).
        // For (d, e), solve ([8, 8; 8, 20] + I/16) * [d, e] = [12, 36]. The two regressions
        // have independent posteriors. Their mean total change is -0.483 + 1.987 * 0.970.
        // Allow six standard errors for 500 effective draws (posterior SDs about 0.71 and 0.23).
        var table = new SampleTable(lines, "Mediator");
        Assert.Equal(1.444, table.Number("responds", "Change"), 0.20);
        Assert.Equal(-0.483, table.Number("set to 1", "Change"), 0.07);
        // At A = 0 the intercepts average zero. Setting M to 1 adds e to the outcome.
        Assert.Equal(0, table.Number("responds", "Mean D at A=0"), 0.20);
        Assert.Equal(1.987, table.Number("set to 1", "Mean D at A=0"), 0.10);
    }
}
