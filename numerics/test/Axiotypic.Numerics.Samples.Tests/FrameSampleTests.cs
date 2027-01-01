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

    [Fact]
    public async Task AnExportedSurveyKeepsItsReasonsAsCodes()
    {
        var lines = await SampleProgram.OutputAsync("SpssExport.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("SpssExport.fsx"));
        Assert.Equal([
            "The file, read again",
            "--------------------",
            "",
            "respondent satisfaction satisfaction_reason wait visit",
            "---------- ------------ ------------------- ---- ----------",
            "P01 5 NA 12 2024-02-29",
            "P02 NaN Don't know 30 2024-03-01",
            "P03 NaN NA 45 2024-03-02",
            "P04 2 NA NaN 2024-03-04",
            "",
            "4 rows and 5 columns.",
            "",
            "Satisfaction in the file: 5, 98, NaN, 2",
            "1 visit in February. The question was: How satisfied were you with your visit?",
            "The name 'wait (minutes)' has a character other than a letter, a digit or one of . _ @ # $, so SPSS does not allow it. Rename the column."
        ], lines.Select(line => string.Join(' ', line.Split(' ', StringSplitOptions.RemoveEmptyEntries))));
    }

    [Fact]
    public async Task BirthRecordsKeepMissingWeightsOutOfTheMeanAndPointAtDamage()
    {
        var lines = await SampleProgram.OutputAsync("BirthRecords.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("BirthRecords.fsx"));
        Assert.Equal([
            "born year mother_age sex weight_g",
            "---------- ---- ---------- --- --------",
            "2024-01-04 2024 29 F 3420",
            "2024-02-29 2024 31 M NA",
            "",
            "2 rows and 5 columns.",
            "",
            "born year mother_age sex weight_g",
            "---------- ---- ---------- --- --------",
            "2024-03-17 2024 NA F 2870",
            "2024-05-26 2024 22 M 3105",
            "",
            "2 rows and 5 columns.",
            "",
            "born year mother_age sex weight_g",
            "---------- ---- ---------- --- --------",
            "2024-11-09 2024 38 F 3660",
            "",
            "1 row and 5 columns.",
            "",
            "4 of 5 births have a weight. The mean is 3263.75 g.",
            "1 of 3 records can be read.",
            "Line 2, weight_g at position 12: InvalidFormat",
            "Line 3, weight_g at position 14: WrongRecordLength"
        ], lines.Select(line => string.Join(' ', line.Split(' ', StringSplitOptions.RemoveEmptyEntries))));
    }
}
