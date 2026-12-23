// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering.Tests;

/// <summary>
/// Publishes sample consumers trimmed and with Native AOT. Like <see cref="PackageValidationTests"/>, these tests need
/// nuget.org.
/// </summary>
[Trait("Tier", "Functional")]
public sealed class TrimmingTests : IDisposable
{
    private const string Command = "check-trimming";

    private readonly TemporaryDirectory _directory = new();
    private readonly Checkout _checkout;

    public TrimmingTests()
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
    public async Task PassesInEveryForm()
    {
        await PackageValidationTests.CheckAsync(
            _checkout,
            Command,
            "widgets",
            exitCode: 0,
            "Passed Labels.Tests (Ordinary, ",
            "Passed Labels.Tests (Trimmed, ",
            "Passed Labels.Tests (Native AOT, ",
            "Labels checked: 2",
            "### Published sizes: widgets, ");

        // Only Native AOT leaves no assembly for the runtime to load.
        var run = Assert.Single(_checkout.Match("artifacts", "widgets", "*", "forms"));
        Assert.Equal(
            [true, true, false],
            PublishedForms.Names.Select(form => File.Exists(Path.Combine(run, form, "Labels.Tests", "Labels.Tests.dll"))));
    }

    /// <summary>The trimmer cannot tell which type the name stands for, so it warns.</summary>
    [Fact(
        Skip = PackageValidationTests.Reason,
        SkipType = typeof(PackageValidationTests),
        SkipUnless = nameof(PackageValidationTests.IsEnabled))]
    public async Task StopsAtATrimWarning()
    {
        AddToLabels("""Console.WriteLine(Type.GetType(rows[0].Split('|')[0]) is null);""");

        await PackageValidationTests.CheckAsync(
            _checkout, Command, "widgets", exitCode: 1, "Passed Labels.Tests (Ordinary, ", "error IL2057");
    }

    /// <summary>The program hides the warning, so only its output shows that the type is gone.</summary>
    [Fact(
        Skip = PackageValidationTests.Reason,
        SkipType = typeof(PackageValidationTests),
        SkipUnless = nameof(PackageValidationTests.IsEnabled))]
    public async Task StopsWhenTrimmingChangesTheOutput()
    {
        AddToLabels("""
            Hidden.Show("Unused");

            internal static class Hidden
            {
                [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2057")]
                public static void Show(string name)
                {
                    Console.WriteLine($"Found: {Type.GetType(name) is not null}");
                }
            }

            internal static class Unused;
            """);

        await PackageValidationTests.CheckAsync(
            _checkout,
            Command,
            "widgets",
            exitCode: 1,
            "Labels.Tests (Trimmed) printed:",
            "Found: False",
            "Ordinary printed:",
            "Found: True");
    }

    /// <summary>
    /// Without the warning level that the checks set, the SDK hides every trim warning of an F# program.
    /// </summary>
    [Fact(
        Skip = PackageValidationTests.Reason,
        SkipType = typeof(PackageValidationTests),
        SkipUnless = nameof(PackageValidationTests.IsEnabled))]
    public async Task StopsAtATrimWarningInFSharp()
    {
        var consumer = _checkout.PathTo("starter", "test", "PackageConsumers", "Greeting.Tests");
        File.Delete(Path.Combine(consumer, "Program.cs"));
        File.Delete(Path.Combine(consumer, "Greeting.Tests.csproj"));
        await File.WriteAllTextAsync(
            Path.Combine(consumer, "Greeting.Tests.fsproj"),
            """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <Compile Include="Program.fs" />
                <PackageReference Include="FSharp.Core" />
                <PackageReference Include="Axiotypic.Starter" />
              </ItemGroup>
            </Project>
            """,
            TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(
            Path.Combine(consumer, "Program.fs"),
            """printfn "%s" (Axiotypic.Starter.Greeting.For "Ada")""",
            TestContext.Current.CancellationToken);
        SampleRepository.Replace(
            _checkout.PathTo("starter", "eng", PackageContract.FileName),
            """{ "Greeting.Tests": ["Axiotypic.Starter"] }""",
            """{ "Greeting.Tests": ["Axiotypic.Starter", "FSharp.Core"] }, "trimmedConsumers": ["Greeting.Tests"]""");

        // IL2040 also appears, but only as a warning.
        await PackageValidationTests.CheckAsync(
            _checkout,
            Command,
            "starter",
            exitCode: 1,
            "Passed Greeting.Tests (Ordinary, ",
            "warning IL2040",
            "error IL2060: Microsoft.FSharp.Core.PrintfImpl");
    }

    private void AddToLabels(string code)
    {
        SampleRepository.Replace(
            _checkout.PathTo("widgets", "test", "PackageConsumers", "Labels.Tests", "Program.cs"),
            "#if CHECK_COUNT_TYPE",
            $"{code}\n\n#if CHECK_COUNT_TYPE");
    }
}
