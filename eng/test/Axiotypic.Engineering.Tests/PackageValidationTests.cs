// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;

namespace Axiotypic.Engineering.Tests;

/// <summary>
/// Runs the command that the workflows use on small repositories. It restores packages from nuget.org, so these tests run
/// only when <see cref="Variable"/> is true.
/// </summary>
[Trait("Tier", "Functional")]
public sealed class PackageValidationTests : IDisposable
{
    public const string Variable = "AXIOTYPIC_PACKAGE_TESTS";

    internal const string Reason =
        $"Set {Variable} to true. These tests build packages and need nuget.org, a C compiler and Node.js.";

    private readonly TemporaryDirectory _directory = new();

    public static bool IsEnabled { get; } =
        string.Equals(Environment.GetEnvironmentVariable(Variable), "true", StringComparison.OrdinalIgnoreCase);

    public void Dispose()
    {
        _directory.Dispose();
    }

    [Fact(Skip = Reason, SkipUnless = nameof(IsEnabled))]
    public async Task PassesForEachSample()
    {
        var checkout = new SampleRepository(_directory.Path).Checkout;
        // A contract can name a family and none of its packages.
        SampleRepository.Replace(
            checkout.PathTo("starter", "eng", PackageContract.FileName),
            "\"baseline\": \"v1.0.0\",",
            "\"baseline\": \"v1.0.0\", \"families\": { \"widgets\": [] },");

        // The runs share no files, so they can go side by side.
        await Task.WhenAll(
            CheckAsync(
                checkout,
                "check-packages",
                "widgets",
                exitCode: 0,
                "Compared Axiotypic.Widgets with 1.0.0",
                "v1.0.0 did not publish Axiotypic.Widgets.Drafts",
                "Testing consumers with the current fixtures",
                "Labels checked: 2",
                "Testing consumers with the baseline fixtures",
                "Labels checked: 1",
                "Rejected Labels.Tests with CheckCountType",
                "Passed Labels.Tests",
                "Passed Drafts.Tests"),
            CheckAsync(
                checkout,
                "check-packages",
                "gadgets",
                exitCode: 0,
                "v1.0.0 did not publish Axiotypic.Widgets.",
                "v1.0.0 has no fixtures for gadgets",
                "Labels checked: 1"),
            CheckAsync(
                checkout,
                "check-packages",
                "starter",
                exitCode: 0,
                "v1.0.0 did not publish Axiotypic.Starter",
                "Testing consumers",
                "Passed Greeting.Tests"));
    }

    /// <summary>The packages workflow runs this command. The widgets list a consumer for both checks of the forms.</summary>
    [Fact(Skip = Reason, SkipUnless = nameof(IsEnabled))]
    public async Task ChecksAFamilyInEveryFormWithOneBuildOfItsPackages()
    {
        var checkout = new SampleRepository(_directory.Path).Checkout;

        await CheckAsync(
            checkout,
            "check-family",
            "widgets",
            exitCode: 0,
            "Compared Axiotypic.Widgets with 1.0.0",
            "Passed Drafts.Tests",
            "Passed Labels.Tests (Trimmed, ",
            "Passed Labels.Tests (Native AOT, ",
            "Passed Labels.Tests (Browser, ");

        var work = Assert.Single(checkout.Match("artifacts", "widgets", "*"));
        Assert.All(FormCheck.All, check => Assert.True(Directory.Exists(Path.Combine(work, check.Setting))));
        var summary = await File.ReadAllLinesAsync(SummaryOf(checkout), TestContext.Current.CancellationToken);
        Assert.Equal(
            FormCheck.All.Count,
            summary.Count(line => line.StartsWith("### Published sizes: ", StringComparison.Ordinal)));
    }

    /// <summary>The starter lists no consumer for either check of the forms, so its packages and consumers are all.</summary>
    [Fact(Skip = Reason, SkipUnless = nameof(IsEnabled))]
    public async Task ChecksAFamilyWithoutConsumersToPublish()
    {
        var checkout = new SampleRepository(_directory.Path).Checkout;

        await CheckAsync(checkout, "check-family", "starter", exitCode: 0, "Passed Greeting.Tests");

        Assert.False(File.Exists(SummaryOf(checkout)));
    }

    /// <summary>The new text keeps the API and fails a consumer, so nothing more is published.</summary>
    [Fact(Skip = Reason, SkipUnless = nameof(IsEnabled))]
    public async Task ReportsAFaultInAFamilyBeforeItPublishesTheForms()
    {
        var checkout = new SampleRepository(_directory.Path, library =>
            SampleRepository.Replace(Path.Combine(library, "WidgetLabel.cs"), "x{count}", "{count} pcs")).Checkout;

        await CheckAsync(checkout, "check-family", "widgets", exitCode: 1, "Drafts.Tests failed with exit code");

        Assert.Empty(checkout.Match("artifacts", "widgets", "*", FormCheck.Trimming.Setting));
    }

    /// <summary>
    /// The new parameter type breaks callers that are already compiled, but the consumers would still build and pass.
    /// </summary>
    [Fact(Skip = Reason, SkipUnless = nameof(IsEnabled))]
    public async Task StopsAtAnIncompatibleApi()
    {
        var checkout = new SampleRepository(_directory.Path, library =>
        {
            SampleRepository.Replace(Path.Combine(library, "WidgetLabel.cs"), "int count", "long count");
            SampleRepository.Replace(Path.Combine(library, "PublicAPI.Shipped.txt"), "int count", "long count");
        }).Checkout;

        await CheckAsync(checkout, "check-packages", "widgets", exitCode: 1, "CP0002", "dotnet pack failed");
    }

    /// <summary>The new text keeps the API, so only a consumer can notice it.</summary>
    [Fact(Skip = Reason, SkipUnless = nameof(IsEnabled))]
    public async Task StopsWhenAConsumerFails()
    {
        var checkout = new SampleRepository(_directory.Path, library =>
            SampleRepository.Replace(Path.Combine(library, "WidgetLabel.cs"), "x{count}", "{count} pcs")).Checkout;

        await CheckAsync(
            checkout,
            "check-packages",
            "widgets",
            exitCode: 1,
            "Compared Axiotypic.Widgets with 1.0.0",
            "The order changed",
            "Drafts.Tests failed with exit code");
    }

    /// <summary>The file that stands in for the job summary, so that a sample never reaches the real one.</summary>
    internal static string SummaryOf(Checkout checkout)
    {
        return checkout.PathTo("artifacts", "step-summary.md");
    }

    /// <summary>Runs a command on a family and asserts its exit code and some of its output.</summary>
    internal static async Task CheckAsync(
        Checkout checkout, string command, string family, int exitCode, params string[] expected)
    {
        var program = Path.Combine(AppContext.BaseDirectory, "Axiotypic.Engineering.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(SummaryOf(checkout))!);
        var start = new ProcessStartInfo("dotnet", [program, command, family])
        {
            WorkingDirectory = checkout.Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.Environment["GITHUB_STEP_SUMMARY"] = SummaryOf(checkout);

        // A build process that stays alive keeps files of the temporary package cache open, and Windows cannot delete those.
        start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        start.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"] = "0";
        var result = await Process.RunAndCaptureTextAsync(start, TestContext.Current.CancellationToken);
        var log = result.StandardOutput + result.StandardError;
        Assert.True(result.ExitStatus.ExitCode == exitCode, $"{family} exited with {result.ExitStatus.ExitCode}. {log}");
        Assert.All(expected, line => Assert.Contains(line, log, StringComparison.Ordinal));
    }
}
