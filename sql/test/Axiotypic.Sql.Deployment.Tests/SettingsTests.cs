// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment.Tests;

public sealed class SettingsTests
{
    [Fact]
    public async Task Every_setting_is_read_and_relative_paths_start_at_the_file()
    {
        using var directory = new TestDirectory();
        var path = await directory.WriteAsync("deploy/settings.json", """
            {
              // Comments and trailing commas are allowed.
              "journal": { "schema": "ops", "releaseTable": "releases", "stepTable": "steps", "repositoryForUnnamedRows": "example/shop" },
              "environments": { "live": { "publishProfile": "profiles/live.publish.xml", "reportProfile": null } },
              "bundle": { "manifestFile": "bundle.json", "tagPrefix": "release-", "formats": [ { "name": "shop/1", "additionalDatabaseMembers": ["fingerprint"] }, { "name": "shop/2" } ] },
              "steps": { "directory": "once", "columnRetirementMarker": "-- retire:" },
              "sqlPackage": { "fileName": "dotnet", "arguments": ["tool", "run", "sqlpackage", "--"], "workingDirectory": ".." },
              "upgradeCheck": { "databaseSuffix": "_check", "ignoredColumns": ["updated"], "validationFunctions": { "is_email": ["a@example.com"] } },
            }
            """);

        var settings = await SqlDeploymentSettings.LoadAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(("ops", "releases", "steps", "example/shop"), (settings.Journal.Schema, settings.Journal.ReleaseTable, settings.Journal.StepTable, settings.Journal.RepositoryForUnnamedRows));
        Assert.Equal(Path.Combine(directory.FullName, "deploy", "profiles", "live.publish.xml"), settings.Environments["live"].PublishProfile);
        Assert.Null(settings.Environments["live"].ReportProfile);
        Assert.Equal(["shop/1", "shop/2"], settings.Bundle.Formats.Select(format => format.Name));
        Assert.Equal(["fingerprint"], settings.Bundle.Formats[0].AdditionalDatabaseMembers);
        Assert.Equal(directory.FullName, settings.SqlPackage.WorkingDirectory);
        Assert.Equal(["a@example.com"], settings.UpgradeCheck.ValidationFunctions["is_email"]);
        Assert.Equal("dotnet", settings.SqlPackage.FileName);
        // What the file leaves out keeps its default.
        Assert.Equal(new StepSettings().Rules, settings.Steps.Rules);
    }

    [Theory]
    [InlineData("tools/sqlpackage")]
    [InlineData("../tools/sqlpackage")]
    [InlineData("./sqlpackage")]
    public async Task A_relative_path_to_sqlpackage_starts_at_the_settings_file(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        using var directory = new TestDirectory();
        var path = await directory.WriteAsync("deploy/settings.json", $$"""{ "sqlPackage": { "fileName": "{{fileName}}" } }""");

        var settings = await SqlDeploymentSettings.LoadAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(Path.GetFullPath(fileName, Path.Combine(directory.FullName, "deploy")), settings.SqlPackage.FileName);
    }

    [Fact]
    public void A_relative_path_to_sqlpackage_that_no_file_gives_is_refused()
    {
        var settings = new SqlDeploymentSettings { SqlPackage = new SqlPackageSettings { FileName = "tools/sqlpackage" } };

        Assert.Contains("current directory", Assert.Throws<SqlDeploymentException>(() => new SqlDeployer(settings)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "jurnal": {} }""", "jurnal")]
    [InlineData("""{ "environments": { "live": {} }, "environments": {} }""", "not valid settings")]
    [InlineData("""{ "environments": { "live": {}, "live": {} } }""", "not valid settings")]
    [InlineData("""{ "environments": { "live": null } }""", "'live' is null")]
    [InlineData("""{ "journal": { "schema": "a.b" } }""", "a.b")]
    [InlineData("""{ "journal": { "releaseTable": "rows", "stepTable": "ROWS" } }""", "different tables")]
    [InlineData("""{ "bundle": { "formats": [] } }""", "no bundle format")]
    [InlineData("""{ "bundle": { "formats": [null] } }""", "bundle format")]
    [InlineData("""{ "bundle": { "formats": [{"name":"test", "additionalDatabaseMembers":["file"]}] } }""", "file")]
    [InlineData("""{ "bundle": { "formats": [{"name":"test", "additionalDatabaseMembers":["build","build"]}] } }""", "build")]
    [InlineData("""{ "bundle": { "formats": [{"name":"test", "additionalDatabaseMembers":[null]}] } }""", "member")]
    [InlineData("""{ "bundle": { "manifestFile": "../schemas.json" } }""", "not a file name")]
    [InlineData("""{ "bundle": { "manifestFile": "..\\schemas.json" } }""", "not a file name")]
    [InlineData("""{ "bundle": { "manifestFile": "shop.dacpac:schemas.json" } }""", "not a file name")]
    [InlineData("""{ "bundle": { "manifestFile": ".." } }""", "not a file name")]
    [InlineData("""{ "steps": { "directory": "../steps" } }""", "not beneath the project")]
    [InlineData("""{ "steps": { "directory": "\\steps" } }""", "not beneath the project")]
    [InlineData("""{ "steps": { "rules": "drop table dbo.widget;" } }""", "comment")]
    [InlineData("""{ "sqlPackage": { "properties": ["/p:CreateNewDatabase=True"] } }""", "CreateNewDatabase")]
    [InlineData("""{ "sqlPackage": { "properties": ["/p: CreateNewDatabase =True"] } }""", "CreateNewDatabase")]
    [InlineData("""{ "sqlPackage": { "properties": [null] } }""", "property")]
    [InlineData("""{ "sqlPackage": { "arguments": [null] } }""", "argument")]
    [InlineData("""{ "sqlPackage": { "properties": ["/p:blockOnPossibleDataLoss=True"] } }""", "BlockOnPossibleDataLoss")]
    [InlineData("""{ "sqlPackage": { "properties": ["/TargetDatabaseName:other"] } }""", "TargetDatabaseName")]
    [InlineData("""{ "upgradeCheck": { "databaseSuffix": "" } }""", "suffix")]
    [InlineData("""{ "upgradeCheck": { "ignoredColumns": [null] } }""", "column")]
    [InlineData("""{ "upgradeCheck": { "validationFunctions": {"is_email": null} } }""", "function")]
    [InlineData("""{ "upgradeCheck": { "validationFunctions": {"is_email": [null]} } }""", "function")]
    [InlineData("""{ "upgradeCheck": { "serverLock": "Local\\install" } }""", "slash")]
    [InlineData("""{ "upgradeCheck": { "serverLock": "Global\\shop\\install" } }""", "slash")]
    [InlineData("""{ "upgradeCheck": { "serverLock": "Global\\" } }""", "need a name")]
    [InlineData("null", "null")]
    [InlineData("{", "not valid settings")]
    public async Task Settings_that_are_unknown_or_unsafe_are_refused(string json, string expected)
    {
        using var directory = new TestDirectory();
        var path = await directory.WriteAsync("settings.json", json);

        var exception = await Assert.ThrowsAsync<SqlDeploymentException>(() => SqlDeploymentSettings.LoadAsync(path, TestContext.Current.CancellationToken));

        Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<Project><PropertyGroup><CreateNewDatabase> true </CreateNewDatabase></PropertyGroup></Project>", "CreateNewDatabase")]
    [InlineData("<Project><PropertyGroup><TargetConnectionString>Server=elsewhere</TargetConnectionString></PropertyGroup></Project>", "TargetConnectionString")]
    [InlineData("<Project>", "not well-formed")]
    public async Task A_profile_that_would_drop_or_redirect_the_target_is_refused(string profile, string expected)
    {
        using var directory = new TestDirectory();
        var settings = new SqlDeploymentSettings
        {
            Environments = new Dictionary<string, EnvironmentSettings> { ["live"] = new() { PublishProfile = await directory.WriteAsync("live.publish.xml", profile) } },
        };

        var exception = await Assert.ThrowsAsync<SqlDeploymentException>(() => PublishProfile.ForPublishAsync(settings, "live", directory.FullName, TestContext.Current.CancellationToken));

        Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_environment_that_the_settings_do_not_name_is_refused_once_they_name_any()
    {
        using var directory = new TestDirectory();
        var settings = new SqlDeploymentSettings { Environments = new Dictionary<string, EnvironmentSettings> { ["live"] = new() } };

        var exception = await Assert.ThrowsAsync<SqlDeploymentException>(() => PublishProfile.ForPublishAsync(settings, "Live", directory.FullName, TestContext.Current.CancellationToken));
        var any = await PublishProfile.ForPublishAsync(new SqlDeploymentSettings(), "Live", directory.FullName, TestContext.Current.CancellationToken);

        Assert.Contains("live", exception.Message, StringComparison.Ordinal);
        Assert.Equal("built-in publish", any.Name);
    }

    [Fact]
    public async Task A_missing_sqlpackage_fails_with_its_name()
    {
        using var directory = new TestDirectory();
        var settings = new SqlDeploymentSettings { SqlPackage = new SqlPackageSettings { FileName = "axiotypic-no-such-program" } };

        var verdict = await new SqlDeployer(settings).ReportAsync(
            new ReportRequest
            {
                Database = "shop",
                Environment = "test",
                Target = new SqlServerTarget("localhost", "shop", SqlSignIn.FromAccessToken("token")),
                DacpacPath = await DacpacFile.WriteAsync(directory.FullName),
                OutputDirectory = Path.Combine(directory.FullName, "out"),
            },
            TestContext.Current.CancellationToken);

        verdict.AssertOutcome(DeploymentOutcome.Failed);
        Assert.Contains("axiotypic-no-such-program", verdict.Failure, StringComparison.Ordinal);
        Assert.Equal(verdict.ToJson(), await File.ReadAllTextAsync(Path.Combine(directory.FullName, "out", DeploymentVerdict.FileName), TestContext.Current.CancellationToken));
    }
}
