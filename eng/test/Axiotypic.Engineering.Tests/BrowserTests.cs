// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering.Tests;

/// <summary>
/// Publishes a sample consumer for the browser and runs it in Node.js. Like <see cref="PackageValidationTests"/>, these
/// tests need nuget.org.
/// </summary>
[Trait("Tier", "Functional")]
public sealed class BrowserTests : IDisposable
{
    private const string Command = "check-browser";

    private readonly TemporaryDirectory _directory = new();
    private readonly Checkout _checkout;

    public BrowserTests()
    {
        _checkout = new SampleRepository(_directory.Path).Checkout;
    }

    public void Dispose()
    {
        _directory.Dispose();
    }

    [Fact(
        Skip = PackageValidationTests.Reason,
        SkipType = typeof(PackageValidationTests),
        SkipUnless = nameof(PackageValidationTests.IsEnabled))]
    public async Task PassesInTheBrowser()
    {
        await PackageValidationTests.CheckAsync(
            _checkout,
            Command,
            "widgets",
            exitCode: 0,
            "Passed Labels.Tests (Ordinary, ",
            "Passed Labels.Tests (Browser, ",
            "Labels checked: 2",
            "| Consumer | Ordinary | Browser |");

        // The restore gets only the runtime that the program uses. Mono would add its own package.
        var runtime = Assert.Single(
            _checkout.Match("artifacts", "widgets", "*", "forms", "cache", "microsoft.netcore.app.runtime.*browser-wasm"));
        Assert.Equal("microsoft.netcore.app.runtime.browser-wasm", Path.GetFileName(runtime));
    }

    [Fact(
        Skip = PackageValidationTests.Reason,
        SkipType = typeof(PackageValidationTests),
        SkipUnless = nameof(PackageValidationTests.IsEnabled))]
    public async Task StopsWhenTheBrowserChangesTheOutput()
    {
        SampleRepository.AddToLabels(_checkout, """Console.WriteLine($"Browser: {OperatingSystem.IsBrowser()}");""");

        await PackageValidationTests.CheckAsync(
            _checkout,
            Command,
            "widgets",
            exitCode: 1,
            "Labels.Tests (Browser) printed:",
            "Browser: True",
            "Ordinary printed:",
            "Browser: False");
    }

    /// <summary>
    /// Node.js alone would ignore the exit code, and would leave out the message of an exception in an async program.
    /// </summary>
    [Theory(
        Skip = PackageValidationTests.Reason,
        SkipType = typeof(PackageValidationTests),
        SkipUnless = nameof(PackageValidationTests.IsEnabled))]
    [InlineData("return OperatingSystem.IsBrowser() ? 3 : 0;", "Labels.Tests (Browser) failed with exit code 3.")]
    [InlineData(
        """
        await System.Threading.Tasks.Task.Yield();
        if (OperatingSystem.IsBrowser())
        {
            throw new InvalidOperationException("No label fits.");
        }
        """,
        "Labels.Tests (Browser) failed with exit code 1.",
        "InvalidOperationException: No label fits.")]
    public async Task StopsWhenTheProgramFails(string code, params string[] expected)
    {
        SampleRepository.AddToLabels(_checkout, code);

        await PackageValidationTests.CheckAsync(
            _checkout, Command, "widgets", exitCode: 1, ["Passed Labels.Tests (Ordinary, ", .. expected]);
    }
}
