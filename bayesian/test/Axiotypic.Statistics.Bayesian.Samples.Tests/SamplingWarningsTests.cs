// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples;

/// <summary>Checks the fixed-seed simulation against the table in the sampling guide.</summary>
[Trait("Tier", "Functional")]
public sealed class SamplingWarningsTests
{
    [Fact]
    public async Task TheGuideCountsTrialsWithAnyOfTheThreeWarnings()
    {
        // The sample shares the assembly name of the comparison program so it can use the same diagnostics.
        var program = Path.Combine(SampleProgram.DirectoryFor("SamplingWarnings"), "Axiotypic.Statistics.Bayesian.NutsComparison.dll");
        var result = await SampleProgram.RunAsync("dotnet", TimeSpan.FromMinutes(10), TestContext.Current.CancellationToken, program);
        result.EnsureSuccess();
        var lines = result.StandardOutput.Split('\n');
        Assert.Contains("Each row counts warnings in 20,000 trials.", lines);
        var table = new SampleTable(lines, "Mean ESS");
        Assert.Equal(["4,000", "1,333", "1,000", "706", "444", "400"], table.Labels);
        Assert.Equal(["0", "12", "184", "1119", "7610", "11919"], table.Labels.Select(label => table[label, "Warnings"]));
        Assert.Equal("0.060 %", table["1,333", "1 quantity"]);
        Assert.Equal("5.83 %", table["1,333", "Any of 100"]);
        Assert.Equal("45.13 %", table["1,333", "Any of 1,000"]);
    }
}
