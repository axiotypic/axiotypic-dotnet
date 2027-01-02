// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Statistics.Bayesian;

public sealed class AttemptContentTests
{
    private const string Name = "x|y\n\u202Ez";
    private const string Private = "Caller data in exception message";
    private static readonly ObservationTarget s_observations = new("y", [Name, "b", "c", "d"], "distance", "history");
    private static readonly ScoringTarget s_target = new("y", LikelihoodKind.Density, [0, 1, 2, 3], null, null, Identity: s_observations);
    private static readonly ContentOptions s_one = new() { MaxRows = 1 };

    [Fact]
    public void RefitTotalsKeepUnresolvedScoresAndCountHiddenFailures()
    {
        var score = Original();
        var first = new RefitAttempt(score.Pointwise[0], Job(0)) { Elpd = -1.5 };
        var report = new RefitReport(score, [first, new(score.Pointwise[1], Job(1, RefitStatus.Failed)),
            new(score.Pointwise[2], Job(2, RefitStatus.NotStarted)), new(score.Pointwise[3], Job(3, RefitStatus.NotStarted))]);
        var table = Table(report, s_one);
        Assert.Equal("Warnings: 4. Unresolved: 3.", table.Title!.ToString());
        Assert.Equal([Name, "50", "Succeeded", "0.9", "-1", "-1.5"], Assert.Single(table.Rows).Select(cell => cell.ToString()));
        Assert.Equal(new OmittedRows(1, 3), table.OmittedRows);
        var text = TextContentWriter.Render(report, s_one);
        Assert.Contains("Warning: Incomplete. Failed accounts for 1 of 4 attempts.", text, StringComparison.Ordinal);
        Assert.Contains("Warning: Incomplete. NotStarted accounts for 2 of 4 attempts.", text, StringComparison.Ordinal);
        Assert.Contains("original estimates for unresolved units", text, StringComparison.Ordinal);
        Assert.Contains("Total ELPD = -10.5.", text, StringComparison.Ordinal);
        Assert.Equal(string.Empty, Table(report).Rows[1][5].ToString());
        CheckNamesAndFailure(report);
    }

    [Fact]
    public void PrintingNeverRebuildsATrainingModelOrExposesACallerMessage()
    {
        var calls = 0;
        var report = Original().RefitFlagged(new NutsOptions(50), _ =>
        {
            calls++;
            throw new InvalidOperationException(Private);
        }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(4, calls);
        CheckNamesAndFailure(report);
        Assert.Equal(4, calls);
    }

    [Fact]
    public void TheFoldScoreSumsUnitsAndTheReportWithholdsAnIncompleteTotal()
    {
        var first = Fold(8, RefitStatus.Succeeded, [-1.25, -0.5]);
        var second = Fold(10, RefitStatus.Succeeded, [-3.5]);
        var complete = new CrossValidationReport([first, second], [.. first.Units, .. second.Units]);
        Assert.Equal(["8", "Succeeded", "2", "-1.75"], Table(complete).Rows[0].Select(cell => cell.ToString()));
        Assert.Equal(["10", "Succeeded", "1", "-3.5"], Table(complete).Rows[1].Select(cell => cell.ToString()));
        Assert.Contains("Total ELPD = -5.25.", TextContentWriter.Render(complete, s_one), StringComparison.Ordinal);
        Assert.DoesNotContain("Warning:", complete.ToString(), StringComparison.Ordinal);
        var failed = Fold(-6, RefitStatus.CheckFailed, [null]);
        var incomplete = new CrossValidationReport([first, failed], [.. first.Units, .. failed.Units]);
        Assert.Equal(["-6", "CheckFailed", "1", ""], Table(incomplete).Rows[1].Select(cell => cell.ToString()));
        var text = TextContentWriter.Render(incomplete, s_one);
        Assert.Contains("Warning: Incomplete. CheckFailed accounts for 1 of 2 attempts.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Total ELPD", text, StringComparison.Ordinal);
        Assert.Equal(new OmittedRows(1, 1), Table(incomplete, s_one).OmittedRows);
        Assert.Throws<ArgumentNullException>("options", () => complete.ToContent(null!));
    }

    [Fact]
    public void InterleavedFoldsCanHaveAFiniteTotalEvenWhenAFoldScoreOverflows()
    {
        var first = Fold(1, RefitStatus.Succeeded, [1e308, 1e308]);
        var second = Fold(2, RefitStatus.Succeeded, [-1e308, -1e308]);
        var report = new CrossValidationReport([first, second], [first.Units[0], second.Units[0], first.Units[1], second.Units[1]]);
        Assert.All(Table(report).Rows, row => Assert.Equal("Out of range", row[3].ToString()));
        Assert.Contains("Total ELPD = 0.", report.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ForecastsExplainTheMissingErrorAndKeepTheTotalOnlyForCompleteReports()
    {
        var first = new ForecastAttempt(Job(1), s_observations, 2) { Elpd = -2.5 };
        var second = new ForecastAttempt(Job(2), s_observations, 2) { Elpd = -1.75, RefitReason = "Low effective sample size." };
        var complete = new ForecastValidationReport(s_target, 2, [first, second]);
        Assert.Equal("Forecast horizon of 2 periods", Table(complete).Title!.ToString());
        Assert.Equal([Name, "Succeeded", "-2.5", ""], Table(complete).Rows[0].Select(cell => cell.ToString()));
        Assert.Equal(["b", "Succeeded", "-1.75", second.RefitReason], Table(complete).Rows[1].Select(cell => cell.ToString()));
        var text = TextContentWriter.Render(complete, s_one);
        Assert.Contains("Total ELPD = -4.25.", text, StringComparison.Ordinal);
        Assert.Contains("no standard error", text, StringComparison.Ordinal);
        Assert.Contains("training histories overlap", text, StringComparison.Ordinal);
        Assert.Contains("windows share observations", text, StringComparison.Ordinal);
        var incomplete = new ForecastValidationReport(s_target, 2, [first, new(Job(2, RefitStatus.Failed), s_observations, 2)]);
        Assert.Equal(string.Empty, Table(incomplete).Rows[1][2].ToString());
        Assert.DoesNotContain("Total ELPD", incomplete.ToString(), StringComparison.Ordinal);
        Assert.Contains("Failed accounts for 1 of 2", TextContentWriter.Render(incomplete, s_one), StringComparison.Ordinal);
        CheckNamesAndFailure(incomplete);
    }

    [Fact]
    public void OneOriginCannotEstimateVariationAcrossForecasts()
    {
        var attempt = new ForecastAttempt(Job(1), s_observations, 2) { Elpd = -2.5 };
        var report = new ForecastValidationReport(s_target, 2, [attempt]);
        var text = report.ToString();
        Assert.Contains("no standard error", text, StringComparison.Ordinal);
        Assert.Contains("only one forecast origin", text, StringComparison.Ordinal);
        Assert.DoesNotContain("overlap", text, StringComparison.Ordinal);
    }

    [Fact]
    public void DisjointForecastWindowsStillShareTrainingHistory()
    {
        var observations = new ObservationTarget("y", ["a", "b", "c", "d", "e"], "distance", "history");
        var target = s_target with { Data = [0, 1, 2, 3, 4], Identity = observations };
        var first = new ForecastAttempt(Job(1), observations, 2) { Elpd = -2.5 };
        var second = new ForecastAttempt(Job(3), observations, 2) { Elpd = -1.75 };
        var report = new ForecastValidationReport(target, 2, [first, second]);
        var text = TextContentWriter.Render(report, s_one);
        Assert.Contains("no standard error", text, StringComparison.Ordinal);
        Assert.Contains("training histories overlap", text, StringComparison.Ordinal);
        Assert.DoesNotContain("share observations", text, StringComparison.Ordinal);
    }

    [Fact]
    public void InfluenceShowsTheFullMeanAndTheSignedChangeOnlyWhereAvailable()
    {
        var score = Original();
        var first = new RefitAttempt(score.Pointwise[0], Job(0)) { Estimate = new("mu", 2.5, 1, 1, 4, 60, 1) };
        var report = new InfluenceReport(new InfluenceTarget(s_observations, "mu", "cm"), score,
            new("mu", 3.25, 1, 1, 5, 50, 1), [first, new(score.Pointwise[1], Job(1, RefitStatus.Failed))]);
        var table = Table(report);
        Assert.Equal("Full mean of mu (cm) = 3.25", table.Title!.ToString());
        Assert.Equal([Name, "Succeeded", "2.5", "-0.75"], table.Rows[0].Select(cell => cell.ToString()));
        Assert.Equal(["b", "Failed (InvalidOperationException)", "", ""], table.Rows[1].Select(cell => cell.ToString()));
        Assert.Contains("Failed accounts for 1 of 2", TextContentWriter.Render(report, s_one), StringComparison.Ordinal);
        CheckNamesAndFailure(report);
    }

    private static void CheckNamesAndFailure(IContentSource report)
    {
        var text = report.ToString()!;
        var markdown = MarkdownContentWriter.Render(report);
        var html = HtmlContentWriter.Render(report);
        Assert.Contains(@"x|y\n\u202Ez", text, StringComparison.Ordinal);
        Assert.Contains(@"x\|y\\n\\u202Ez", markdown, StringComparison.Ordinal);
        Assert.Contains(@"x|y\n\u202Ez", html, StringComparison.Ordinal);
        foreach (var rendered in new[] { text, markdown, html })
        {
            Assert.Contains(nameof(InvalidOperationException), rendered, StringComparison.Ordinal);
            Assert.DoesNotContain(Private, rendered, StringComparison.Ordinal);
        }

        Assert.Throws<ArgumentNullException>("options", () => report.ToContent(null!));
    }

    private static TableBlock Table(IContentSource report, ContentOptions? options = null) =>
        Assert.IsType<TableBlock>(report.ToContent(options ?? ContentOptions.Default).Blocks[0]);

    private static PredictiveScore Original() => new(s_target, PredictiveCriterion.PsisLoo,
        [new(0, -1, 0.5, 0.9, true), new(1, -2, 0.5, 0.8, true), new(2, -3, 0.5, 0.8, true), new(3, -4, 0.5, 0.8, true)],
        [-0.5, -1.5, -2.5, -3.5]);

    private static ValidationFold Fold(int key, RefitStatus status, double?[] scores) => new(Job(key, status),
        [.. scores.Select((value, i) => new ValidationUnit(i, key, [i], [0, 1], [0, 1]) { Elpd = value })]);

    private static RefitJob Job(int key, RefitStatus status = RefitStatus.Succeeded)
    {
        var job = new RefitJob(key, new NutsOptions(50), 0);
        if (status != RefitStatus.NotStarted)
        {
            job.Execute(() => status == RefitStatus.Failed ? throw new InvalidOperationException(Private)
                : status == RefitStatus.Succeeded, TestContext.Current.CancellationToken);
        }

        return job;
    }
}
