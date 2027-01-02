// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Pages;

public class PlanPageTests
{
    [Fact]
    public void Tiles_HaveTheResults()
    {
        var page = Create(Examples.Plan);

        Assert.Null(page.Notice);
        Assert.Equal(
            [
                ("Power", "80.1%", "of a one-sided test, if the gain is exactly 5 points"),
                ("Probability of success", "66.7%", "averaged over the plausible gains"),
                ("Size for 80% success", "148", "per group; 64 for 80% power"),
                ("Exaggeration", "1.12×", "average of significant results"),
            ],
            page.Tiles.Select(tile => (tile.Label, tile.Value, tile.Caption)));
    }

    [Fact]
    public void TargetOutOfReach_IsExplained()
    {
        var page = Create(Examples.Plan with { TargetPercent = 98 });

        Assert.Equal(
            new(true, "No size reaches 98%",
                "The highest possible is 95.2%, because 4.8% of the plausible gains are below zero."), page.Notice);
        Assert.Equal(("None", "The highest possible is 95.2%."), (page.Tiles[2].Value, page.Tiles[2].Caption));
        Assert.Equal(
            "If the gain is exactly 5, 130 per group is enough for 98%. Allowing for the uncertainty in the gain, no size is enough.",
            page.Charts[1].Subtitle);
    }

    // The same numbers as in the table of issue 2368.
    [Fact]
    public void TwoSidedTest_HasItsIntervalAndItsWrongClaims()
    {
        var inputs = Examples.Plan with { Claim = StudyClaim.GainOrLoss, Level = 0.05 };
        var page = Create(inputs);

        Assert.Equal("of a two-sided test, if the gain is exactly 5 points", page.Tiles[0].Caption);
        Assert.Equal(
            [
                ("Narrow interval", "52.0%", "95% interval at most 7 points wide; 71 per group for 80%"),
                ("Wrong direction", "<0.1%", "of significant results are losses, if the gain is exactly 5 points"),
            ],
            page.Tiles.Skip(4).Select(tile => (tile.Label, tile.Value, tile.Caption)));
        Assert.Equal(["People per group", "Power", "Probability of success", "Narrow interval"], page.Table!.Headings);
        Assert.Contains(page.Table.Rows, row => row.SequenceEqual(["64", "80.1%", "66.7%", "52.0%"]));
        Assert.Equal("82.8%", Create(inputs with { Size = 71 }).Tiles[4].Value);
        Assert.Equal("95% interval at most 0.05 points wide; over 1,000,000 per group for 80%",
            Create(inputs with { NarrowWidth = 0.05 }).Tiles[4].Caption);

        // A small study of a small gain.
        Assert.Equal("5.3%", Create(inputs with { Gain = 2, Size = 20 }).Tiles[5].Value);
    }

    [Fact]
    public void GainThatMatters_NeedsALargerStudy()
    {
        var page = Create(Examples.Plan with { GainThatMatters = 2 });

        Assert.Null(page.Notice);
        Assert.Equal(("65.5%", "that the gain is at least 2 points and the study finds it"), (page.Tiles[1].Value, page.Tiles[1].Caption));
        Assert.Equal(("189", "per group; 64 for 80% power"), (page.Tiles[2].Value, page.Tiles[2].Caption));
    }

    [Fact]
    public void TargetAboveTheCeilingOfGainsThatMatter_HasNoSize()
    {
        var page = Create(Examples.Plan with { GainThatMatters = 2, TargetPercent = 85 });

        Assert.Equal(
            new(true, "No size reaches 85%",
                "The highest possible is 84.1%, because 15.9% of the plausible gains are below 2 points."), page.Notice);
        Assert.Equal(("None", "The highest possible is 84.1%."), (page.Tiles[2].Value, page.Tiles[2].Caption));
    }

    [Fact]
    public void GainThatIsTooSmall_IsExplained()
    {
        var page = Create(Examples.Plan with { Gain = 0.001, GainIsUncertain = false });

        Assert.Equal("No size up to 1,000,000 reaches 80%", page.Notice?.Title);
        Assert.Equal("Over 1,000,000", page.Tiles[2].Value);
    }

    [Fact]
    public void UncertainGainThatIsTooSmall_IsNotOutOfReach()
    {
        // It takes 1,124,892 per group, which is more than the search tries.
        var page = Create(Examples.Plan with { Gain = 0.05, GainStandardDeviation = 0.025 });

        Assert.Equal(new(true, "No size up to 1,000,000 reaches 80%", "A larger one would, because the highest possible is 97.7%."),
            page.Notice);
        Assert.Equal(("Over 1,000,000", "The highest possible is 97.7%."), (page.Tiles[2].Value, page.Tiles[2].Caption));
        Assert.EndsWith("Allowing for the uncertainty in the gain, no size up to 1,000,000 does.", page.Charts[1].Subtitle,
            StringComparison.Ordinal);
        Assert.DoesNotContain("no size is enough", StudyReport.ToMarkdown(page), StringComparison.Ordinal);
    }

    [Fact]
    public void CertainGain_ShowsTheSmallestGainInstead()
    {
        var tile = Create(Examples.Plan with { GainIsUncertain = false }).Tiles[1];

        Assert.Equal(("Smallest gain it finds", "4.99", "points, with 80% power"), (tile.Label, tile.Value, tile.Caption));
    }

    [Fact]
    public void Table_HasThePlannedSize()
    {
        var table = Create(Examples.Plan).Table!;

        Assert.Equal(["People per group", "Power", "Probability of success"], table.Headings);
        Assert.Contains(table.Rows, row => row.SequenceEqual(["64", "80.1%", "66.7%"]));
        Assert.InRange(table.Rows.Length, 8, 15);
    }

    [Fact]
    public void InputsWithProblems_SayWhatIsMissing()
    {
        Assert.Equal(new(false, "Start with the gain", "Enter the gain you expect. The results appear here."),
            StudyPage.ForProblems(new StudyExample().ToInputs()).Notice);
        Assert.Equal(new(true, "One input needs a change", "Enter a number from 0.001 to 100,000."),
            StudyPage.ForProblems((Examples.Plan with { StandardDeviation = 0 }).ToInputs()).Notice);
        Assert.Equal("Some inputs need a change",
            StudyPage.ForProblems((Examples.Plan with { StandardDeviation = 0, Size = 0 }).ToInputs()).Notice?.Title);
    }

    private static StudyPage Create(StudyExample inputs) => inputs.ToPage();
}
