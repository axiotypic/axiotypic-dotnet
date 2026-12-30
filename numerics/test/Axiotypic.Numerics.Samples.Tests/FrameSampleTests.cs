// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Samples;

[Trait("Tier", "Functional")]
public sealed class FrameSampleTests
{
    [Fact]
    public async Task OnlyTheTwoVisitsAtSiteAHaveAKnownFee()
    {
        var lines = await SampleProgram.OutputAsync("CombineVisits.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("CombineVisits.fsx"));

        // One space between the cells, so that the test does not depend on the widths of the columns.
        Assert.Equal([
            "2 of the 3 visits have a fee.",
            "",
            "visit site fee stage score",
            "----- ---- ---- ------ -----",
            "101 A 12.5 before 5",
            "101 A 12.5 after 6",
            "102 B NaN before 6",
            "102 B NaN after 8",
            "103 A 12.5 before 4",
            "103 A 12.5 after 7",
            "",
            "6 rows and 5 columns.",
            "",
            "The rows of the fee table for visits 101, 102 and 103 are 0, -1 and 0."
        ], lines.Select(line => string.Join(' ', line.Split(' ', StringSplitOptions.RemoveEmptyEntries))));
    }
}
