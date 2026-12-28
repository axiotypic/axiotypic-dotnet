// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Samples;

[Trait("Tier", "Functional")]
public sealed class FrameSampleTests
{
    [Theory]
    [InlineData("CombineVisits.cs")]
    [InlineData("CombineVisits.fsx")]
    public async Task OnlyTheTwoVisitsAtSiteAHaveAKnownFee(string program)
    {
        var lines = await SampleProgram.OutputAsync(program);
        Assert.Equal([
            "Visits with a fee 2 of 3",
            "101 before 5 fee 12.50",
            "101 after 6 fee 12.50",
            "102 before 6 fee unknown",
            "102 after 8 fee unknown",
            "103 before 4 fee 12.50",
            "103 after 7 fee 12.50",
            "Fee source rows 0, -1, 0"
        ], lines);
    }
}
