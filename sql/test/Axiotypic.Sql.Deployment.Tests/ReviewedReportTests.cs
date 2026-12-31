// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Nodes;

namespace Axiotypic.Sql.Deployment.Tests;

public sealed class ReviewedReportTests
{
    private const string First = "PRINT N'Refreshing View [dbo].[a]...';\nGO\nEXECUTE sp_refreshsqlmodule N'[dbo].[a]';\nGO\n";
    private const string Second = "PRINT N'Refreshing View [dbo].[b]...';\nGO\nEXECUTE sp_refreshsqlmodule N'[dbo].[b]';\nGO\n";

    [Fact]
    public void A_run_of_module_refreshes_can_change_order()
    {
        var comparison = PublishScripts.Compare(First + Second, (Second + First).ReplaceLineEndings("\r\n"));

        Assert.True(comparison.Equal);
        Assert.True(comparison.RefreshRunsSorted);
    }

    [Theory]
    [InlineData("", "select 1;", 1, "", "select 1;")]
    [InlineData("go", "go\n", 2, null, "")]
    [InlineData("go\r\n\r\n", "go\n", 3, "", null)]
    [InlineData("a\r\nb\nc", "a\nB\nC", 2, "b", "B")]
    [InlineData("a\rb\nc", "a\rb\nd", 2, "c", "d")]
    public void The_first_difference_distinguishes_an_empty_line_from_the_end_of_a_script(
        string reviewed, string fresh, int line, string? oldText, string? newText)
    {
        var comparison = PublishScripts.Compare(reviewed, fresh);

        Assert.False(comparison.Equal);
        Assert.Equal(new ScriptDifference(line, oldText, newText), comparison.FirstDifference);
    }

    [Theory]
    [InlineData("select [", "];")]
    [InlineData("-- comment\u2028\"\nselect \"", "\";")]
    [InlineData("-- comment\f\"\nselect \"", "\";")]
    [InlineData("select \"", "\";")]
    [InlineData("/*", "*/")]
    [InlineData("select '", "';")]
    public void Text_inside_another_token_cannot_be_reordered_as_module_refreshes(string start, string end)
    {
        var comparison = PublishScripts.Compare(start + "\n" + First + Second + end, start + "\n" + Second + First + end);

        Assert.False(comparison.Equal);
        Assert.Equal(2 + start.Count(character => character == '\n'), comparison.FirstDifference!.Line);
    }

    [Fact]
    public void Quotes_in_a_SQLCMD_path_do_not_change_the_context_of_a_refresh()
    {
        const string Include = ":r ./O'Brien.sql\n";

        Assert.True(PublishScripts.Compare(Include + First + Second, Include + Second + First).Equal);
    }

    [Theory]
    [InlineData("report.propertyOverrides")]
    [InlineData("release.dacpac.sha256")]
    [InlineData("release.bundleFormat")]
    public async Task The_reviewed_arguments_and_release_must_match_the_publish(string field)
    {
        using var directory = new TestDirectory();
        var (verdict, release, publish) = CreateReview();
        var token = TestContext.Current.CancellationToken;
        await directory.WriteAsync(DeploymentGates.ScriptFile, First);
        await verdict.WriteAsync(directory.FullName);
        Assert.Equal(First, (await ReviewedReport.ReadAsync(directory.FullName, verdict, release, publish, token)).Script);

        var json = JsonNode.Parse(verdict.ToJson())!;
        switch (field)
        {
            case "report.propertyOverrides":
                // Same text when joined, but one argument instead of two.
                json["report"]!["propertyOverrides"] = new JsonArray("/p:One=True /p:Two=False");
                break;
            case "release.dacpac.sha256":
                json["release"]!["dacpac"]!["sha256"] = new string('c', 64);
                break;
            case "release.bundleFormat":
                json["release"]!["bundleFormat"] = "v2";
                break;
        }
        await directory.WriteAsync(DeploymentVerdict.FileName, json.ToJsonString());

        var error = await Assert.ThrowsAsync<SqlDeploymentException>(() => ReviewedReport.ReadAsync(directory.FullName, verdict, release, publish, token));
        Assert.Contains(field, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_return_from_another_repository_must_have_been_reviewed_for_that_repository()
    {
        using var directory = new TestDirectory();
        var (verdict, release, publish) = CreateReview();
        var token = TestContext.Current.CancellationToken;
        await directory.WriteAsync(DeploymentGates.ScriptFile, First);
        await verdict.WriteAsync(directory.FullName);
        var prior = new PriorRelease { Repository = "example/elsewhere", Order = ReleaseOrder.MovedBack, Message = "Returned" };
        var returning = release with { Prior = prior };

        var missing = await Assert.ThrowsAsync<SqlDeploymentException>(() =>
            ReviewedReport.ReadAsync(directory.FullName, verdict, returning, publish, token));
        Assert.Contains("release.prior.order", missing.Message, StringComparison.Ordinal);

        await (verdict with { Release = returning }).WriteAsync(directory.FullName);
        var different = release with { Prior = prior with { Repository = "example/other" } };
        var mismatch = await Assert.ThrowsAsync<SqlDeploymentException>(() =>
            ReviewedReport.ReadAsync(directory.FullName, verdict, different, publish, token));
        Assert.Contains("release.prior.repository", mismatch.Message, StringComparison.Ordinal);

        var same = release with { Prior = prior with { Repository = "Example/Elsewhere" } };
        Assert.Equal(First, (await ReviewedReport.ReadAsync(directory.FullName, verdict, same, publish, token)).Script);
        var retry = release with { Prior = prior with { Order = ReleaseOrder.Retry, Repository = release.Repository } };
        Assert.Equal(First, (await ReviewedReport.ReadAsync(directory.FullName, verdict, retry, publish, token)).Script);
    }

    private static (DeploymentVerdict Verdict, ReleaseSection Release, PublishSection Publish) CreateReview()
    {
        var dacpac = new DacpacSummary("shop.dacpac", new string('a', 64), null);
        var release = new ReleaseSection { Repository = "example/shop", Tag = "v1.0", Commit = Deployment.Commit, BundleFormat = "v1", Dacpac = dacpac };
        var publish = new PublishSection
        {
            Profile = "test",
            ProfileSha256 = new string('b', 64),
            PropertyOverrides = ["/p:One=True", "/p:Two=False"],
            AllowDestructive = false,
            AllowDataLoss = false,
            Phase = PublishPhase.Checking,
        };
        var verdict = new DeploymentVerdict
        {
            Command = "report",
            Outcome = DeploymentOutcome.Permitted,
            DatabaseId = "shop",
            Environment = "test",
            Target = new VerdictTarget("server", "shop"),
            Release = release,
            Report = new ReportSection
            {
                Dacpac = dacpac,
                Profile = publish.Profile,
                ProfileSha256 = publish.ProfileSha256,
                PropertyOverrides = publish.PropertyOverrides,
                AllowDestructive = false,
                AllowDataLoss = false,
                UsesDeployScriptPath = true,
                Operations = [],
                Alerts = [],
                DataLoss = [],
                Collation = new CollationCheck("a", "a", [], null),
            },
        };
        return (verdict, release, publish);
    }
}
