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
        AddProject("first", @"..\..\..\second\src\Second\Second.csproj");
        AddProject("second", "../../../third/src/Third/Third.csproj");
        AddProject("third", "../Other/Other.csproj");
        AddProject("fourth", "../Other/Other.csproj");
        AddProject("fifth", "../Other/Other.csproj");
        AddContract("first", "");
        AddContract("fourth", """, "families": { "fifth": ["Fifth"] }""");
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
    [InlineData("third/benchmarks/Third.Benchmarks/Program.cs", "")]
    [InlineData("fifth/src/fifth/Fifth.cs", "fourth")]
    [InlineData("docs/guide.md", "")]
    [InlineData("eng/Version.props", "first,fourth")]
    [InlineData("Directory.Packages.props", "first,fourth")]
    [InlineData(".github/workflows/packages.yml", "first,fourth")]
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

    [Fact]
    public void FindsTheFamiliesThatMeasurementsBuildsFrom()
    {
        Assert.Equal(
            ["collections", "numerics", "values"],
            PackageFamilies.FindDependencies(TemporaryDirectory.Source, "measurements"));
    }

    private void AddProject(string family, string reference)
    {
        _directory.Write(
            $"{family}/src/{family}/{family}.csproj",
            $"""<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><ProjectReference Include="{reference}" /></ItemGroup></Project>""");
    }

    private void AddContract(string family, string settings)
    {
        _directory.Write(
            $"{family}/eng/PackageContract.jsonc",
            $$"""{ "baseline": "v1.0.0", "releaseOrder": [], "packages": {}, "consumers": {}{{settings}} }""");
    }
}
