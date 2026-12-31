// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment.Tests;

public sealed class DeploymentRequestTests
{
    private static readonly SqlSignIn s_signIn = SqlSignIn.FromAccessToken("token");
    private static readonly SqlServerTarget s_target = new("nowhere.invalid", "Shop_Staging", s_signIn);
    private static readonly ReleaseRequest s_release = new()
    {
        Repository = Deployment.Repository,
        BundleDirectory = "bundle",
        Tag = "v1.0.0",
        Commit = Deployment.Commit,
    };

    [Fact]
    public void Report_factories_distinguish_the_source_and_name_bad_arguments()
    {
        var preview = ReportRequest.ForDacpac("shop", "test", s_target, "shop.dacpac", "output");
        Assert.Equal("shop.dacpac", preview.DacpacPath);
        Assert.Null(preview.Release);
        Assert.Equal("shop", preview.DatabaseId);
        Assert.Equal("Shop_Staging", preview.Target.DatabaseName);
        var review = ReportRequest.ForRelease("shop", "test", s_target, s_release, "review");
        Assert.Same(s_release, review.Release);
        Assert.Null(review.DacpacPath);
        Assert.Equal("review", review.OutputDirectory);
        Assert.False(review.AllowDataLoss);
        Assert.False(review.AllowDestructive);

        Assert.Throws<ArgumentException>("databaseId", () => ReportRequest.ForRelease("../shop", "test", s_target, s_release, "review"));
        Assert.Throws<ArgumentException>("environment", () => ReportRequest.ForRelease("shop", " ", s_target, s_release, "review"));
        Assert.Throws<ArgumentNullException>("target", () => ReportRequest.ForDacpac("shop", "test", null!, "shop.dacpac", "output"));
        Assert.Throws<ArgumentException>("dacpacPath", () => ReportRequest.ForDacpac("shop", "test", s_target, "", "output"));
        Assert.Throws<ArgumentNullException>("release", () => ReportRequest.ForRelease("shop", "test", s_target, null!, "review"));
        Assert.Throws<ArgumentException>("outputDirectory", () => ReportRequest.ForRelease("shop", "test", s_target, s_release, " "));
    }

    [Fact]
    public async Task A_bad_request_leaves_the_previous_run_in_place()
    {
        using var directory = new TestDirectory();
        var verdict = await directory.WriteAsync("verdict.json", "previous");
        var script = await directory.WriteAsync("publish-script.sql", "reviewed");
        var deployer = new SqlDeployer();
        var token = TestContext.Current.CancellationToken;
        var report = ReportRequest.ForDacpac("shop", "test", s_target, "shop.dacpac", directory.FullName);
        foreach (var bad in (ReportRequest[])
            [
                report with { DacpacPath = null },
                report with { Release = s_release },
                report with { DacpacPath = " " },
                report with { DacpacPath = "invalid\0path" },
                report with { DatabaseId = "../shop" },
                report with { Environment = "" },
                report with { DacpacPath = null, Release = s_release with { BundleDirectory = " " } },
                report with { DacpacPath = null, Release = s_release with { Tag = " " } },
            ])
        {
            await Assert.ThrowsAsync<ArgumentException>("request", () => deployer.ReportAsync(bad, token));
        }

        await Assert.ThrowsAsync<ArgumentNullException>("request", () => deployer.ReportAsync(report with { Target = null! }, token));
        var publish = Publish(directory.FullName);
        await Assert.ThrowsAsync<ArgumentException>("request", () => deployer.PublishAsync(publish with { RunUrl = "relative" }, token));
        await Assert.ThrowsAsync<ArgumentNullException>("request", () => deployer.PublishAsync(publish with { Release = null! }, token));
        await Assert.ThrowsAsync<ArgumentNullException>("request", () => deployer.PublishAsync(publish with { Release = s_release with { Tag = null! } }, token));
        var upgrade = Upgrade(directory.FullName);
        await Assert.ThrowsAsync<ArgumentException>("request", () => deployer.CheckUpgradeAsync(upgrade with { PreviousDacpacPath = " " }, token));
        await Assert.ThrowsAsync<ArgumentException>("request", () => deployer.CheckUpgradeAsync(upgrade with { StepDirectory = " " }, token));
        Assert.Equal("previous", await File.ReadAllTextAsync(verdict, token));
        Assert.Equal("reviewed", await File.ReadAllTextAsync(script, token));
    }

    [Fact]
    public async Task Prior_cancellation_keeps_previous_files_and_skips_sign_in()
    {
        using var directory = new TestDirectory();
        var verdict = await directory.WriteAsync("verdict.json", "previous");
        var script = await directory.WriteAsync("publish-script.sql", "reviewed");
        var statement = await directory.WriteAsync("journal-row.sql", "recovery");
        var token = new CancellationToken(canceled: true);
        var deployer = new SqlDeployer();
        var report = ReportRequest.ForDacpac("shop", "test", s_target, "shop.dacpac", directory.FullName);
        var target = new SqlServerTarget("nowhere.invalid", "Shop_Staging",
            SqlSignIn.FromAccessTokenProvider(_ => throw new InvalidOperationException("Unexpected sign-in.")));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => deployer.ReportAsync(report, token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => deployer.PublishAsync(Publish(directory.FullName), token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => deployer.CheckUpgradeAsync(Upgrade(directory.FullName), token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => deployer.GetStatusAsync(target, token));

        Assert.Equal("previous", await File.ReadAllTextAsync(verdict, TestContext.Current.CancellationToken));
        Assert.Equal("reviewed", await File.ReadAllTextAsync(script, TestContext.Current.CancellationToken));
        Assert.Equal("recovery", await File.ReadAllTextAsync(statement, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("shop.dacpac")]
    public async Task A_project_check_observes_prior_cancellation_before_reading_any_file(string? dacpac)
    {
        var files = new SqlProjectFiles(new SqlDeploymentSettings());
        var token = new CancellationToken(canceled: true);
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => files.CheckAsync("absent.sqlproj", dacpac, token));

        Assert.Equal(token, error.CancellationToken);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_link_to_the_review_or_its_parent_cannot_replace_the_review(bool parent)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows lets only some users make a symbolic link.");
        using var directory = new TestDirectory();
        var verdict = await directory.WriteAsync("run/review/verdict.json", "approved");
        var script = await directory.WriteAsync("run/review/publish-script.sql", "reviewed");
        var reviewed = Path.GetDirectoryName(verdict)!;
        var link = Directory.CreateSymbolicLink(Path.Combine(directory.FullName, "latest"), parent ? "run" : Path.Combine("run", "review"));
        var output = parent ? Path.Combine(link.FullName, "review") : link.FullName;
        var request = Publish(output) with { ReviewedDirectory = reviewed };
        var token = TestContext.Current.CancellationToken;

        await Assert.ThrowsAsync<SqlDeploymentException>(() => new SqlDeployer().PublishAsync(request, token));
        Assert.Equal("approved", await File.ReadAllTextAsync(verdict, token));
        Assert.Equal("reviewed", await File.ReadAllTextAsync(script, token));
        Assert.Equal(["publish-script.sql", "verdict.json"], Directory.EnumerateFiles(reviewed).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    private static PublishRequest Publish(string output) => new()
    {
        DatabaseId = "shop",
        Environment = "test",
        Target = s_target,
        OutputDirectory = output,
        ReviewedDirectory = Path.Combine(output, "review"),
        Release = s_release,
    };

    private static UpgradeCheckRequest Upgrade(string output) => new()
    {
        DatabaseId = "shop",
        Environment = "test",
        Server = s_target.Server,
        SignIn = s_signIn,
        DacpacPath = "shop.dacpac",
        OutputDirectory = output,
    };
}
