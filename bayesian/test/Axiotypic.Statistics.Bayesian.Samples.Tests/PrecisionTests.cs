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
        Assert.Equal(7, lines.Length);
        Assert.Equal("Sampling checks passed: True", lines[0]);

        // The posterior is exactly Normal(0.75, 0.5). See ReferenceValues/README.md.
        Check(lines[2], "P(signal > 1)", 0.3085375387, 0.07, 0.02);
        Check(lines[3], "Median", 0.75, 0.09, 0.02);
        Check(lines[4], "95th percentile", 1.5724268135, 0.12, 0.01);
        Check(lines[5], "Standard deviation", 0.5, 0.05, 0.01);
        Assert.Equal("P(signal > 5) | 0.0000 | - | InsufficientEvents | 0.01 | False", lines[6]);

        static void Check(string line, string label, double reference, double limit, double tolerance)
        {
            var fields = line.Split(" | ");
            Assert.Equal(label, fields[0]);
            Assert.Equal(reference, SampleEstimate.Number(fields[1]), limit);
            Assert.True(SampleEstimate.Number(fields[2]) > 0);
            var error = SampleEstimate.Number(fields[3]);
            Assert.True(error > 0);
            Assert.Equal(tolerance, SampleEstimate.Number(fields[4]));
            Assert.Equal((error <= tolerance).ToString(), fields[5]);
        }
    }
}
