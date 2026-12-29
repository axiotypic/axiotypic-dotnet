// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class PrecisionTests
{
    [Fact]
    public async Task BothLanguagesReportPrecisionInTheUnitsOfEachQuantity()
    {
        var lines = await SampleProgram.OutputAsync("Precision.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("Precision.fsx"));
        Assert.Contains("Sampling checks passed.", lines);
        var table = new SampleTable(lines, "Quantity");
        Assert.Equal(["P(signal > 1)", "Median", "95th percentile", "Standard deviation", "P(signal > 5)"], table.Labels);

        // The posterior is exactly Normal(0.75, 0.5). See ReferenceValues/README.md.
        Check("P(signal > 1)", 0.3085375387, 0.07, 0.02);
        Check("Median", 0.75, 0.09, 0.02);
        Check("95th percentile", 1.5724268135, 0.12, 0.01);
        Check("Standard deviation", 0.5, 0.05, 0.01);
        const string Rare = "P(signal > 5)";
        Assert.Equal("0.0000", table[Rare, "Estimate"]);
        Assert.Empty(table[Rare, "ESS"]);
        Assert.Empty(table[Rare, "MCSE"]);
        Assert.Equal("InsufficientEvents", table[Rare, "Reason"]);
        Assert.Equal("0.01", table[Rare, "Tolerance"]);
        Assert.Equal("False", table[Rare, "Met"]);

        void Check(string label, double reference, double limit, double tolerance)
        {
            Assert.Equal(reference, table.Number(label, "Estimate"), limit);
            Assert.True(table.Number(label, "ESS") > 0);
            var error = table.Number(label, "MCSE");
            Assert.True(error > 0);
            Assert.Equal(tolerance, table.Number(label, "Tolerance"));
            Assert.Equal((error <= tolerance).ToString(), table[label, "Met"]);
            Assert.Empty(table[label, "Reason"]);
        }
    }
}
