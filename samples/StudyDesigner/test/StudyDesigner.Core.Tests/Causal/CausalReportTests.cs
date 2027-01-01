// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using static StudyDesigner.Core.Causal.CausalExamples;

namespace StudyDesigner.Core.Causal;

public class CausalReportTests
{
    [Fact]
    public void Markdown_HasTheQuestionAndTheAnswer()
    {
        var report = CausalReport.ToMarkdown(GetPage(Tutored));

        Assert.Contains("| Adjusted for | Prior grade and exam version |", report, StringComparison.Ordinal);
        Assert.Contains("This analysis answers the question. Adjusting for prior grade", report, StringComparison.Ordinal);
        Assert.Contains("| Power | 85.1% | with 150 people |", report, StringComparison.Ordinal);
        Assert.Contains("| Distance | Tutoring | \u22120.40 |", report, StringComparison.Ordinal);
        Assert.Contains("| Nothing | 0.36 | Prior grade affects both |", report, StringComparison.Ordinal);
        Assert.Contains("| Prior grade and practice | among people with the same tutoring |", report, StringComparison.Ordinal);
    }

    [Fact]
    public void Html_HasTheWaysOut()
    {
        var report = CausalReport.ToHtml(GetPage(Unmeasured));

        Assert.Contains("<td>Motivation (not measured)</td>", report, StringComparison.Ordinal);
        Assert.Contains("<td>Choose who gets tutoring at random</td>", report, StringComparison.Ordinal);
        Assert.DoesNotContain("What each choice costs", report, StringComparison.Ordinal);
    }

    [Fact]
    public void Markdown_HasTheFrontDoorAnalysis()
    {
        var report = CausalReport.ToMarkdown(GetPage(Smoking));

        Assert.Contains("## Front-door analysis", report, StringComparison.Ordinal);
        Assert.Contains("| The coefficient of tar |", report, StringComparison.Ordinal);
        Assert.Contains("## Other ways to answer it", report, StringComparison.Ordinal);
        Assert.DoesNotContain("Front-door", CausalReport.ToMarkdown(GetPage(Unmeasured)), StringComparison.Ordinal);
    }

    // A name comes from a person or a file, so the report must not take it for markup.
    [Fact]
    public void Names_AreNotMarkup()
    {
        var page = GetPage(Tutored.WithGraph(Tutored.Graph.Rename(Grade, "<b>Grade</b> | *x*")));

        Assert.DoesNotContain("<b>", CausalReport.ToHtml(page), StringComparison.Ordinal);
        Assert.DoesNotContain("| *x*", CausalReport.ToMarkdown(page), StringComparison.Ordinal);
    }

    [Fact]
    public void Report_NeedsResults() => Assert.Throws<ArgumentException>(
        "page", () => CausalReport.ToMarkdown(CausalPage.ForProblems(Tutored with { People = 1 })));
}
