// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class RefitProgramTests
{
    [Fact]
    public async Task BothProgramsRepairTheSameWarnedRowAndRetainTheOriginalScore()
    {
        var lines = await SampleProgram.OutputAsync("Refits.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("Refits.fsx"));
        var first = Replacement("Response 2.25");
        var second = Replacement("Response 2.50");
        Assert.NotEqual(first, second);

        double Replacement(string heading)
        {
            var section = SampleTable.Section(lines, heading);
            Assert.Contains("Warnings: 1. Unresolved: 0.", section);
            var table = new SampleTable(section, "Row");
            Assert.Equal("f", Assert.Single(table.Labels));
            Assert.Equal("7155", table["f", "Seed"]);
            Assert.Equal("Succeeded", table["f", "Status"]);
            Assert.True(table.Number("f", "Pareto k") >= 0.7);
            var original = table.Number("f", "Original");
            var replacement = table.Number("f", "Replacement");
            Assert.NotEqual(original, replacement);
            return replacement;
        }
    }
}
