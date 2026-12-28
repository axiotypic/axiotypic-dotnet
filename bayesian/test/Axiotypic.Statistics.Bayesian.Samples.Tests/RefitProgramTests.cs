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
        Assert.Equal("Response | 2.25 | warnings 1 | unresolved 0", lines[0]);
        Assert.Equal("Response | 2.50 | warnings 1 | unresolved 0", lines[2]);
        var first = Replacement(lines[1]);
        var second = Replacement(lines[3]);
        Assert.NotEqual(first, second);

        static double Replacement(string line)
        {
            var fields = line.Split('|', StringSplitOptions.TrimEntries);
            Assert.Equal(["Refit", "f", "7155", "Succeeded"], fields[..4]);
            Assert.True(SampleEstimate.Number(fields[4].Split(' ')[1]) >= 0.7);
            var original = SampleEstimate.Number(fields[5].Split(' ')[1]);
            var replacement = SampleEstimate.Number(fields[6].Split(' ')[1]);
            Assert.NotEqual(original, replacement);
            return replacement;
        }
    }
}
