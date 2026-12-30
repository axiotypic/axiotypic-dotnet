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

    [Fact]
    public async Task AgesKeepTheirBandsAndEqualScoresShareAGroup()
    {
        var lines = await SampleProgram.OutputAsync("AgeBands.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("AgeBands.fsx"));
        Assert.Equal([
            "Row 0 of column 'age' holds 14, which is outside the bins. They go from 15 to 35 and are closed on the left. Use open ends to keep such values.",
            "",
            "age score age_band",
            "--- ----- --------",
            "14 31 below 15",
            "15 40 15–24",
            "24 40 15–24",
            "25 52 25–34",
            "NA 47 NA",
            "",
            "5 rows and 3 columns.",
            "",
            "age age_band",
            "--- -----------",
            "24 15–24",
            "41 35 and over",
            "",
            "2 rows and 2 columns.",
            "",
            "The bands are below 15, 15–24, 25–34, 35 and over.",
            "They hold 0, 1, 0, 1 people.",
            "The scores give 3 groups.",
            "",
            "score score_group",
            "----- -------------",
            "31 40 and below",
            "40 40 and below",
            "40 40 and below",
            "52 over 47",
            "47 over 40 to 47",
            "",
            "5 rows and 2 columns."
        ], lines.Select(line => string.Join(' ', line.Split(' ', StringSplitOptions.RemoveEmptyEntries))));
    }
}
