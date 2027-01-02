// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Pages;

public class StudyReportTests
{
    [Fact]
    public void Markdown_HasTheInputsAndTheResults()
    {
        var report = StudyReport.ToMarkdown(PlanPage.Create(
            new StudyPlanner().Plan(Examples.Plan with { TargetPercent = 98 }, TestContext.Current.CancellationToken)));

        Assert.Contains("| Expected gain | 5 points |", report, StringComparison.Ordinal);
        Assert.Contains("| Significance level | 0.025 |", report, StringComparison.Ordinal);
        Assert.Contains("| Probability of success | 66.7% | averaged over the plausible gains |", report, StringComparison.Ordinal);
        Assert.Contains("No size reaches 98%. The highest possible is 95.2%", report, StringComparison.Ordinal);
        Assert.Contains("| 64 | 80.1% | 66.7% |", report, StringComparison.Ordinal);
    }

    // Two regressions can have the same names and the same inputs but another spread, and then they have another power.
    [Fact]
    public void Regression_HasTheSpreadThatItsPowerNeeds()
    {
        Assert.Contains("| Spread of the coefficient | 0.796944 times the standard deviation of scores.", GetReport(0.7969435661444589),
            StringComparison.Ordinal);
        Assert.Contains("| Spread of the coefficient | 0.9 times the standard deviation of scores.", GetReport(0.9), StringComparison.Ordinal);

        static string GetReport(double spread) => StudyReport.ToMarkdown(PlanPage.Create(new StudyPlanner().Plan(
            Examples.Regression with { Regression = Examples.Regression.Regression! with { Spread = spread } },
            TestContext.Current.CancellationToken)));
    }

    [Fact]
    public void Html_HasTheSimulation()
    {
        var page = SimulationPage.Create(new(Examples.Simulation with { Sizes = "50, 70" })
        {
            Finished = [Results.Create(50, 0.6), Results.Create(70, 0.8)],
        });
        var report = StudyReport.ToHtml(page);

        Assert.Contains("<td>200 for each size and truth, with seed 1702</td>", report, StringComparison.Ordinal);
        Assert.Contains("<td>80.0% (75.0 to 85.0)</td>", report, StringComparison.Ordinal);
    }
}
