// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class SimulationProgramTests
{
    [Fact]
    public async Task BothLanguagesRunTheSameThreeExperiments()
    {
        var lines = await SampleProgram.OutputAsync("Simulations.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("Simulations.fsx"));
        Assert.Equal(2, lines.Count(line => line.Contains("exact bias", StringComparison.Ordinal)));
        Assert.Equal(3, lines.Count(line => line.Contains("log likelihood", StringComparison.Ordinal)));
        Assert.Equal(8, lines.Count(line => line.Contains("mean prediction RMSE", StringComparison.Ordinal)));
        Assert.DoesNotContain(lines, line => line.Contains("unresolved", StringComparison.Ordinal));
    }
}
