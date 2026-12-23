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

        // The command adds the same table to the job summary.
        Assert.StartsWith(
            "### Published sizes: widgets, ",
            await File.ReadAllTextAsync(PackageValidationTests.SummaryOf(_checkout), TestContext.Current.CancellationToken),
            StringComparison.Ordinal);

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
        await ReplaceGreetingAsync("fsproj", """printfn "%s" (Axiotypic.Starter.Greeting.For "Ada")""");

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

    /// <summary>
    /// The trimmed program works, so only the Native AOT compiler can object. The program is in F#, because the C# compiler
    /// has an analyzer that gives the same warning first.
    /// </summary>
    [Fact(
        Skip = PackageValidationTests.Reason,
        SkipType = typeof(PackageValidationTests),
        SkipUnless = nameof(PackageValidationTests.IsEnabled))]
    public async Task StopsAtANativeAotWarning()
    {
        await ReplaceGreetingAsync(
            "fsproj",
            """
            open System.Diagnostics.CodeAnalysis
            open System.Runtime.CompilerServices

            type Greeter =
                [<RequiresDynamicCode("test"); MethodImpl(MethodImplOptions.NoInlining)>]
                static member Greet() =
                    System.Console.WriteLine(Axiotypic.Starter.Greeting.For "Ada")

            Greeter.Greet()
            """);

        await PackageValidationTests.CheckAsync(
            _checkout, Command, "starter", exitCode: 1, "Passed Greeting.Tests (Trimmed, ", "error IL3050");
    }

    [Fact(
        Skip = PackageValidationTests.Reason,
        SkipType = typeof(PackageValidationTests),
        SkipUnless = nameof(PackageValidationTests.IsEnabled))]
    public async Task PassesForACSharpProgramThatUsesFSharpCore()
    {
        await ReplaceGreetingAsync(
            "csproj",
            """
            using System;
            using Microsoft.FSharp.Core;

            Console.WriteLine(FSharpOption<string>.Some(Axiotypic.Starter.Greeting.For("Ada")).Value);
            """);

        await PackageValidationTests.CheckAsync(
            _checkout, Command, "starter", exitCode: 0, "warning IL2040", "Passed Greeting.Tests (Native AOT, ");
    }

    /// <summary>The program asks the trimmer to remove a resource that it does not have.</summary>
    [Fact(
        Skip = PackageValidationTests.Reason,
        SkipType = typeof(PackageValidationTests),
        SkipUnless = nameof(PackageValidationTests.IsEnabled))]
    public async Task StopsAtAnyOtherMissingResource()
    {
        await ReplaceGreetingAsync(
            "csproj",
            """System.Console.WriteLine(Axiotypic.Starter.Greeting.For("Ada"));""",
            """<EmbeddedResource Include="ILLink.Substitutions.xml" LogicalName="ILLink.Substitutions.xml" />""");
        await File.WriteAllTextAsync(
            Path.Combine(Greeting, "ILLink.Substitutions.xml"),
            """
            <linker>
              <assembly fullname="Greeting.Tests">
                <resource name="Absent.txt" action="remove" />
              </assembly>
            </linker>
            """,
            TestContext.Current.CancellationToken);

        await PackageValidationTests.CheckAsync(
            _checkout, Command, "starter", exitCode: 1, "Greeting.Tests (Trimmed) gave a trim warning: ", "'Absent.txt'");
    }

    private string Greeting => _checkout.PathTo("starter", "test", "PackageConsumers", "Greeting.Tests");

    /// <summary>Writes the starter's consumer again, with a reference to FSharp.Core, and lists it for trimming.</summary>
    private async Task ReplaceGreetingAsync(string projectType, string code, string item = "")
    {
        File.Delete(Path.Combine(Greeting, "Program.cs"));
        File.Delete(Path.Combine(Greeting, "Greeting.Tests.csproj"));
        var program = projectType == "fsproj" ? "Program.fs" : "Program.cs";
        await File.WriteAllTextAsync(
            Path.Combine(Greeting, $"Greeting.Tests.{projectType}"),
            $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                {(projectType == "fsproj" ? $"""<Compile Include="{program}" />""" : "")}
                {item}
                <PackageReference Include="FSharp.Core" />
                <PackageReference Include="Axiotypic.Starter" />
              </ItemGroup>
            </Project>
            """,
            TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(Greeting, program), code, TestContext.Current.CancellationToken);
        SampleRepository.Replace(
            _checkout.PathTo("starter", "eng", PackageContract.FileName),
            """{ "Greeting.Tests": ["Axiotypic.Starter"] }""",
            """{ "Greeting.Tests": ["Axiotypic.Starter", "FSharp.Core"] }, "trimmedConsumers": ["Greeting.Tests"]""");
    }

    private void AddToLabels(string code)
    {
        SampleRepository.Replace(
            _checkout.PathTo("widgets", "test", "PackageConsumers", "Labels.Tests", "Program.cs"),
            "#if CHECK_COUNT_TYPE",
            $"{code}\n\n#if CHECK_COUNT_TYPE");
    }
}
