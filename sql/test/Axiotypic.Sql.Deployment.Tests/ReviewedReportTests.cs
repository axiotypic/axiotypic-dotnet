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
    [InlineData("select [", "];")]
    [InlineData("select \"", "\";")]
    [InlineData("/*", "*/")]
    [InlineData("select '", "';")]
    public void Text_inside_another_token_cannot_be_reordered_as_module_refreshes(string start, string end)
    {
        var comparison = PublishScripts.Compare(start + "\n" + First + Second + end, start + "\n" + Second + First + end);

        Assert.False(comparison.Equal);
        Assert.Equal(2, comparison.FirstDifference!.Line);
    }

    [Fact]
    public async Task The_reviewed_overrides_must_match_argument_by_argument()
    {
        using var directory = new TestDirectory();
        var dacpac = new DacpacSummary("shop.dacpac", new string('a', 64), null);
        var release = new ReleaseSection { Repository = "example/shop", Release = "v1.0", Commit = Deployment.Commit, BundleFormat = "v1", Dacpac = dacpac };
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
            Database = "shop",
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
        var token = TestContext.Current.CancellationToken;
        await directory.WriteAsync(DeploymentGates.ScriptFile, First);
        await verdict.WriteAsync(directory.FullName);
        Assert.Equal(First, (await ReviewedReport.ReadAsync(directory.FullName, verdict, release, publish, token)).Script);

        var json = JsonNode.Parse(verdict.ToJson())!;
        json["report"]!["propertyOverrides"] = new JsonArray("/p:One=True /p:Two=False");
        await directory.WriteAsync(DeploymentVerdict.FileName, json.ToJsonString());

        var error = await Assert.ThrowsAsync<SqlDeploymentException>(() => ReviewedReport.ReadAsync(directory.FullName, verdict, release, publish, token));
        Assert.Contains("report.propertyOverrides", error.Message, StringComparison.Ordinal);
    }
}
