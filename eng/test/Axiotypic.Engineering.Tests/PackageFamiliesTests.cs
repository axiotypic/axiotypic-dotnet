// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering.Tests;

public sealed class PackageFamiliesTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();
    private readonly Checkout _checkout;

    /// <summary>
    /// The first family builds from the second, and that one from the third. The fourth has consumers that use the fifth.
    /// </summary>
    public PackageFamiliesTests()
    {
        _checkout = new(_directory.Path);
        AddProject("first", @"..\..\..\second\src\second\second.csproj");
        AddProject("second", "../../../third/src/third/third.csproj");
        AddProject("third");
        AddProject("fourth");
        AddProject("fifth");
        AddContract("first", "");
        AddContract("fourth", """, "families": { "fifth": ["fifth"] }""");
    }

    public void Dispose()
    {
        _directory.Dispose();
    }

    [Theory]
    [InlineData("first/eng/PackageContract.jsonc", "first")]
    [InlineData("first/test/PackageConsumers/Sample.Tests/Program.cs", "first")]
    [InlineData("first/Directory.Packages.props", "first")]
    [InlineData("second/src/second/Second.cs", "first")]
    [InlineData("third/Directory.Build.props", "first")]
    [InlineData("third/eng/PackageContract.jsonc", "")]
    [InlineData("third/test/Third.Tests/Tests.cs", "")]
    [InlineData("second/samples/Tour/Tour.fsx", "")]
    [InlineData("second/arviz-export/pyproject.toml", "")]
    [InlineData("first/samples/Tour/Tour.cs", "first")]
    [InlineData("third/benchmarks/Third.Benchmarks/Program.cs", "")]
    [InlineData("fifth/src/fifth/Fifth.cs", "fourth")]
    [InlineData("docs/guide.md", "")]
    [InlineData("eng/Version.props", "first,fourth")]
    [InlineData("Directory.Packages.props", "first,fourth")]
    [InlineData(".github/workflows/packages.yml", "first,fourth")]
    [InlineData(".github/workflows/full.yml", "first,fourth")]
    [InlineData(".github/workflows/ci.yml", "")]
    public void SelectsTheFamiliesThatAChangeCanAffect(string path, string families)
    {
        Assert.Equal(families, string.Join(',', PackageFamilies.SelectChanged(_checkout, ["README.md", path])));
    }

    [Fact]
    public void SelectsNothingForNoChange()
    {
        Assert.Empty(PackageFamilies.SelectChanged(_checkout, []));
        Assert.Equal(["first", "fourth"], PackageFamilies.List(_checkout));
    }

    /// <summary>The checks have tests of their own, which build sample packages and take minutes.</summary>
    [Theory]
    [InlineData("eng/src/Axiotypic.Engineering/PackageChecks.cs", true)]
    [InlineData("eng/packages/samples/widgets/src/Axiotypic.Widgets/WidgetLabel.cs", true)]
    [InlineData("Directory.Build.targets", true)]
    [InlineData("global.json", true)]
    [InlineData(".github/workflows/packages.yml", true)]
    [InlineData("first/src/first/First.cs", false)]
    [InlineData("first/eng/PackageContract.jsonc", false)]
    [InlineData("first/test/PackageConsumers/Directory.Packages.props", false)]
    public void KnowsWhichChangesCanAffectTheChecks(string path, bool expected)
    {
        Assert.Equal(expected, PackageFamilies.AffectsChecks(["first/src/first/Other.cs", path]));
    }

    /// <summary>The first family has a contract in both formats, and the third only in the earlier one.</summary>
    [Theory]
    [InlineData("first")]
    [InlineData("third")]
    public void RejectsAContractInTheEarlierFormat(string family)
    {
        _directory.Write($"{family}/eng/PackageContract.psd1", "@{ Baseline = 'v1.0.0' }");

        var reason = $"Convert {family}/eng/PackageContract.psd1 to PackageContract.jsonc, and delete it.";
        Rejected.With(reason, () => PackageFamilies.List(_checkout));
        Rejected.With(reason, () => PackageFamilies.SelectChanged(_checkout, ["docs/guide.md"]));
    }

    [Fact]
    public void AnUnusedAdapterDoesNotBringItsDependenciesIntoTheChecks()
    {
        foreach (var family in new[] { "second", "fifth" })
        {
            _directory.Write(
                $"{family}/src/Adapter/Adapter.csproj",
                """<Project><ItemGroup><ProjectReference Include="../../../other/src/Shared/Shared.csproj" /></ItemGroup></Project>""");
        }

        _directory.Write("other/src/Shared/Shared.csproj", "<Project />");
        Assert.Empty(PackageFamilies.SelectChanged(_checkout, ["other/src/Shared/Shared.cs"]));
    }

    [Fact]
    public void FindsTheFamiliesThatMeasurementsBuildsFrom()
    {
        Assert.Equal(
            ["collections", "content", "core", "numerics", "values"],
            PackageFamilies.FindDependencies(TemporaryDirectory.Source, "measurements"));
    }

    [Fact]
    public void SelectsThePlotConsumerThatEmbedsATypographyTestFont()
    {
        const string font = "typography/test/Axiotypic.Typography.Tests/Fonts/NotoSans-Regular.ttf";
        var selected = PackageFamilies.SelectChanged(TemporaryDirectory.Source, [font]);

        Assert.Equal(["plot", "typography"], selected);
    }

    private void AddProject(string family, string? reference = null)
    {
        _directory.Write(
            $"{family}/src/{family}/{family}.csproj",
            reference is null
                ? "<Project />"
                : $"""<Project><ItemGroup><ProjectReference Include="{reference}" /></ItemGroup></Project>""");
    }

    private void AddContract(string family, string settings)
    {
        _directory.Write(
            $"{family}/eng/PackageContract.jsonc",
            $$"""{ "baseline": "v1.0.0", "releaseOrder": [], "packages": {}, "consumers": {}{{settings}} }""");
    }
}
