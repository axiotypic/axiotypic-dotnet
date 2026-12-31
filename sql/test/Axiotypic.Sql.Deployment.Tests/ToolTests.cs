// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Text.Json;

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>The command-line tool, run as a process.</summary>
[Trait("Tier", "Functional")]
public sealed class ToolTests(SqlProjects projects)
{
    private const string Variable = "AXIOTYPIC_SQL_TOOL_TEST";

    [Theory]
    [InlineData("", "Required command")]
    [InlineData("deploy", "deploy")]
    [InlineData("status --server s --database-name d --azure-cli --json --output markdown", "--json conflicts with --output markdown")]
    [InlineData("status --server s --database-name d --azure-cli -o text --json", "--json conflicts with --output text")]
    [InlineData("status --server s --database-name d --azure-cli --json --output", "Required argument missing for option: '--output'")]
    [InlineData("status --server s --database-name d --azure-cli --json --output json -o html", "'--output' expects a single argument")]
    [InlineData("status --server s --database-name d --azure-cli --json true --json false --output html", "'--json' expects a single argument")]
    [InlineData("status --server s --database-name d --azure-cli --json --output csv", "Argument 'csv' not recognized")]
    [InlineData("status --server s --database-name d", "Give one of --connection-string-env, --access-token-env and --azure-cli")]
    [InlineData("status --server s --database-name d --azure-cli false --settings no-such-file.json", "Give one of")]
    [InlineData("status --server s --database-name d --azure-cli --access-token-env T", "Give one of")]
    [InlineData("status --server s --database-name d --access-token-env AXIOTYPIC_SQL_NOT_SET", "AXIOTYPIC_SQL_NOT_SET is not set")]
    [InlineData("status --server s --database-name d --azure-cli --settings no-such-file.json", "no-such-file.json")]
    [InlineData("report --database d --environment e --database-name d --server s --azure-cli --release v1.0.0", "A release also needs --bundle, --repository, --commit")]
    [InlineData("publish --database d --environment e --database-name d --server s --azure-cli --release v1.0.0", "--reviewed")]
    [InlineData("upgrade-check --database d --environment e --server s --azure-cli", "--dacpac")]
    [InlineData("report --database d --environment a/../../elsewhere --server s --database-name d --dacpac d --azure-cli --settings no-such-file.json", "directory name")]
    [InlineData("publish --database d --environment a/../../elsewhere --server s --database-name d --bundle b --repository a/b --commit c --release v1.0.0 --reviewed r --azure-cli --settings no-such-file.json", "directory name")]
    [InlineData("upgrade-check --database .. --environment e --server s --dacpac d --azure-cli --settings no-such-file.json", "directory name")]
    // The checks of several options must not read one that has no value, or two.
    [InlineData("status --server s --database-name d --access-token-env", "--access-token-env")]
    [InlineData("status --server s --database-name d --azure-cli --connection-string-env A --connection-string-env B", "--connection-string-env")]
    [InlineData("publish --database d --environment e --database-name d --server s --azure-cli --reviewed r --bundle b --repository a/b --release v1.0.0 --commit", "--commit")]
    [InlineData("report --database d --environment e --database-name d --server s --azure-cli --bundle b --repository a/b --commit c --release v1.0.0 --release v1.1.0", "--release")]
    public async Task A_command_line_that_is_wrong_exits_2_and_says_why(string arguments, string expected)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var (exitCode, _, error) = await RunAsync(arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal(2, exitCode);
        Assert.Contains(expected, error, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_blank_directory_is_rejected_before_it_becomes_an_absolute_path()
    {
        var (exitCode, output, error) = await RunAsync(
            "report", "--database-id", "shop", "--environment", "test", "--server", "nowhere.invalid",
            "--database-name", "Shop_Test", "--azure-cli", "--dacpac", "shop.dacpac", "--json",
            "--output-directory", " ", "--settings", "no-such-file.json");

        Assert.Equal(2, exitCode);
        Assert.Empty(output);
        Assert.Contains("--output-directory", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_invalid_request_exits_2_without_writing_a_verdict()
    {
        using var files = new TestDirectory();

        var (exitCode, output, error) = await RunAsync(
            "report", "--database-id", "shop!", "--environment", "test", "--server", "nowhere.invalid",
            "--database-name", "Shop_Test", "--azure-cli", "--dacpac", "shop.dacpac", "--json",
            "--output-directory", files.FullName);

        Assert.Equal(2, exitCode);
        Assert.Empty(output);
        Assert.Contains("database id", error, StringComparison.Ordinal);
        Assert.DoesNotContain("ArgumentException", error, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(files.FullName, "verdict.json")));
    }

    [Fact]
    public async Task A_redirected_upgrade_check_without_yes_exits_before_reading_credentials_or_emitting_json()
    {
        var (exitCode, output, error) = await RunAsync(
            "upgrade-check", "--database-id", "shop", "--environment", "test", "--server", "nowhere.invalid",
            "--access-token-env", "AXIOTYPIC_SQL_NOT_SET", "--dacpac", "shop.dacpac", "--json");

        Assert.Equal(2, exitCode);
        Assert.Empty(output);
        Assert.Contains("Pass --yes", error, StringComparison.Ordinal);
        Assert.DoesNotContain("AXIOTYPIC_SQL_NOT_SET", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("report", "--database-id", "--output-directory")]
    [InlineData("publish", "--database", "--output")]
    public async Task A_failed_run_writes_the_same_verdict_to_standard_output_and_disk(string command, string id, string directory)
    {
        using var files = new TestDirectory();
        var settings = await files.WriteAsync("settings.json", """{ "sqlPackage": { "fileName": "axiotypic-no-such-program" } }""");
        var output = Path.Combine(files.FullName, "run");
        string[] source = command == "report"
            ? ["--dacpac", "shop.dacpac"]
            : ["--reviewed", files.FullName, "--bundle", "bundle", "--repository", "example/shop", "--release", "v1.0.0", "--commit", Deployment.Commit];

        var result = await RunAsync(
        [
            command, id, "shop", "--environment", "test", "--server", "nowhere.invalid",
            "--database-name", "Shop_Test", "--azure-cli", "--settings", settings, "--json", directory, output, .. source,
        ]);

        Assert.Equal(2, result.ExitCode);
        Assert.Contains("axiotypic-no-such-program", result.Error, StringComparison.Ordinal);
        var saved = await File.ReadAllTextAsync(Path.Combine(output, "verdict.json"), TestContext.Current.CancellationToken);
        Assert.Equal(saved + Environment.NewLine, result.Output);
        using var json = JsonDocument.Parse(result.Output);
        Assert.Equal("failed", json.RootElement.GetProperty("outcome").GetString());
        Assert.Equal("shop", json.RootElement.GetProperty("database").GetString());
        Assert.Equal("Shop_Test", json.RootElement.GetProperty("target").GetProperty("databaseName").GetString());
    }

    [Fact]
    public async Task Help_lists_each_command()
    {
        var (exitCode, output, _) = await RunAsync("--help");

        Assert.Equal(0, exitCode);
        Assert.All(["report", "publish", "upgrade-check", "status"], command => Assert.Contains($"  {command} ", output, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_response_file_stands_for_its_arguments()
    {
        using var directory = new TestDirectory();
        var file = Path.Combine(directory.FullName, "arguments.txt");
        await File.WriteAllTextAsync(file, "status\n--help\n", TestContext.Current.CancellationToken);

        var (exitCode, output, _) = await RunAsync($"@{file}");

        Assert.Equal(0, exitCode);
        Assert.Contains("--database-name", output, StringComparison.Ordinal);
        Assert.Contains("--output <html|json|markdown|text>", output, StringComparison.Ordinal);
    }

    [SqlServerFact]
    public async Task A_release_is_reported_published_and_listed()
    {
        await using var deployment = await Deployment.CreateAsync(projects);
        await deployment.InstallAsync("Base");
        var release = await deployment.BundleAsync("Additive", "1.2.0");
        using var directory = new TestDirectory();
        string[] request =
        [
            "--database", deployment.Database.Id, "--environment", "test",
            "--bundle", release.BundleDirectory, "--repository", release.Repository, "--release", release.Tag, "--commit", release.Commit,
            .. Server(deployment),
        ];
        var reviewed = Path.Combine(directory.FullName, "review");
        var published = Path.Combine(directory.FullName, "publish");

        var report = await RunAsync(["report", .. request, "--output", reviewed, "--json"]);
        var publish = await RunAsync(["publish", .. request, "--reviewed", reviewed, "--output-directory", published, "--json"]);
        var status = await RunAsync(["status", .. Server(deployment)]);
        var json = await RunAsync(["status", .. Server(deployment), "--json"]);

        Assert.True(report.ExitCode is 0, report.Output + report.Error);
        Assert.True(publish.ExitCode is 0, publish.Output + publish.Error);
        Assert.Equal(await File.ReadAllTextAsync(Path.Combine(reviewed, "verdict.json"), TestContext.Current.CancellationToken) + Environment.NewLine, report.Output);
        Assert.Equal(await File.ReadAllTextAsync(Path.Combine(published, "verdict.json"), TestContext.Current.CancellationToken) + Environment.NewLine, publish.Output);
        Assert.Contains($"v1.2.0 of {Deployment.Repository}", status.Output, StringComparison.Ordinal);
        Assert.Equal((await deployment.StatusAsync()).ToJson() + Environment.NewLine, json.Output);
        Assert.Equal(status, await RunAsync(["status", .. Server(deployment), "--output", "text"]));
        Assert.Equal(json, await RunAsync(["status", .. Server(deployment), "--output", "json"]));
        Assert.Equal(json, await RunAsync(["status", .. Server(deployment), "--json", "-o", "json"]));
        var markdown = await RunAsync(["status", .. Server(deployment), "--json", "false", "--output", "markdown"]);
        Assert.Equal(0, markdown.ExitCode);
        Assert.Contains("## Releases", markdown.Output, StringComparison.Ordinal);
        Assert.Contains(Deployment.Repository, markdown.Output, StringComparison.Ordinal);
        var html = await RunAsync(["status", .. Server(deployment), "-o", "html"]);
        Assert.Equal(0, html.ExitCode);
        Assert.Contains("<h2>Releases</h2>", html.Output, StringComparison.Ordinal);
        using var document = JsonDocument.Parse(json.Output);
        Assert.Equal("v1.2.0", document.RootElement.GetProperty("releases")[0].GetProperty("release").GetString());
        using var verdict = JsonDocument.Parse(publish.Output);
        Assert.Equal("permitted", verdict.RootElement.GetProperty("outcome").GetString());
        Assert.Equal("recorded", verdict.RootElement.GetProperty("publish").GetProperty("phase").GetString());
    }

    [SqlServerFact]
    public async Task A_refusal_exits_1_and_says_which_check_refused()
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);
        using var directory = new TestDirectory();

        var (exitCode, output, _) = await RunAsync(
        [
            "upgrade-check", "--yes", "--database", deployment.Database.Id, "--environment", "test", "--output", directory.FullName,
            "--previous", projects["Base"], "--dacpac", projects["NoteDropped"],
            "--server", SqlServer.Name, "--connection-string-env", Variable,
        ]);

        Assert.Equal(1, exitCode);
        Assert.Contains("report: refused", output, StringComparison.Ordinal);
    }

    private static string[] Server(Deployment deployment) =>
        ["--server", SqlServer.Name, "--database-name", deployment.Database.Name, "--connection-string-env", Variable];

    private static async Task<(int ExitCode, string Output, string Error)> RunAsync(params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet", [Path.Combine(AppContext.BaseDirectory, "Axiotypic.Sql.Deployment.Tool.dll"), .. arguments])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        if (SqlServer.IsAvailable)
        {
            start.Environment[Variable] = SqlServer.ConnectionString("master");
        }

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        return (process.ExitCode, await output, await error);
    }
}
