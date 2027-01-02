// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Engineering.Tests;

public sealed class TestSelectionTests : IDisposable
{
    private const string EngineeringTests = "Axiotypic.Engineering.Tests";

    private readonly TemporaryDirectory _directory = new();
    private readonly Checkout _checkout;

    /// <summary>
    /// Both libraries have tests. Second builds from First, its tests link a file of First's tests, and it links a
    /// directory of First's data. The tests of the samples find the samples with a wildcard, and one uses Second.
    /// </summary>
    public TestSelectionTests()
    {
        _checkout = new(_directory.Path);
        _directory.Write("Axiotypic.slnx", """
            <Solution>
              <Folder Name="/Engineering/">
                <Project Path="eng/test/Axiotypic.Engineering.Tests/Axiotypic.Engineering.Tests.csproj" />
              </Folder>
              <Folder Name="/Families/">
                <Project Path="first/src/First/First.csproj" />
                <Project Path="first/test/First.Tests/First.Tests.csproj" />
                <Project Path="second/src/Second/Second.fsproj" />
                <Project Path="second/test/Second.Tests/Second.Tests.fsproj" />
                <Project Path="second/samples/Tour/Tour.csproj" />
                <Project Path="second/test/Samples.Tests/Samples.Tests.csproj" />
                <Project Path="third/benchmarks/Third.Benchmarks/Third.Benchmarks.csproj" />
              </Folder>
            </Solution>
            """);
        AddProject("eng/test/Axiotypic.Engineering.Tests/Axiotypic.Engineering.Tests.csproj");
        AddProject("first/src/First/First.csproj", """<PackageReference Include="Another.Package" />""");
        AddProject("first/test/First.Tests/First.Tests.csproj", """
            <Content Include="Data/*.json" /><ProjectReference Include="..\..\src\First\First.csproj" />
            """);
        AddProject("second/src/Second/Second.fsproj", """
            <ProjectReference Include="../../../first/src/First/First.csproj" />
            <EmbeddedResource Include="../../../first/data/tables/**/*.txt" />
            """);
        AddProject("second/test/Second.Tests/Second.Tests.fsproj", """
            <Compile Include="../../../first/test/First.Tests/Reference.cs;../../../third/shared/Input.cs" />
            <ProjectReference Include="../../src/Second/Second.fsproj" />
            """);
        AddProject("second/samples/Tour/Tour.csproj", """<ProjectReference Include="../../src/Second/Second.fsproj" />""");
        AddProject("second/test/Samples.Tests/Samples.Tests.csproj", """
            <Sample Include="../../samples/*/*.*proj" /><ProjectReference Include="@(Sample)" />
            """);
        AddProject("third/benchmarks/Third.Benchmarks/Third.Benchmarks.csproj");
    }

    public void Dispose()
    {
        _directory.Dispose();
    }

    [Theory]
    [InlineData("first/src/First/First.cs", "First.Tests,Second.Tests,Samples.Tests")]
    [InlineData("first/src/First/AnalyzerReleases.Shipped.md", "First.Tests,Second.Tests,Samples.Tests")]
    [InlineData("first/test/First.Tests/Data/values.json", "First.Tests")]
    [InlineData("first/test/First.Tests/Reference.cs", "First.Tests,Second.Tests")]
    [InlineData("first/data/tables/2026/january.txt", "Second.Tests,Samples.Tests")]
    [InlineData("second/src/Second/Second.fs", "Second.Tests,Samples.Tests")]
    [InlineData("second/samples/Tour/Program.cs", "Samples.Tests")]
    [InlineData("third/shared/Input.cs", "Second.Tests")]
    public void SelectsTheTestsThatReadAChangedFile(string path, string expected)
    {
        Assert.Equal($"{EngineeringTests},{expected}", Select(path));
    }

    [Theory]
    [InlineData("third/benchmarks/Third.Benchmarks/Program.cs")]
    [InlineData("third/test/PackageConsumers/Third.Tests/Program.cs")]
    [InlineData("third/eng/PackageContract.jsonc")]
    [InlineData("docs/design-graph.fsx")]
    [InlineData("proofs/lakefile.toml")]
    [InlineData("site/Build.cs")]
    public void SelectsOnlyTheEngineeringTestsForAFileThatNoOtherTestReads(string path)
    {
        Assert.Equal(EngineeringTests, Select(path));
    }

    /// <summary>
    /// The second and third are in directories that no project names, although their names start with that of a project.
    /// </summary>
    [Theory]
    [InlineData("first/data/other.txt")]
    [InlineData("first/src/First.Extra/Extra.cs")]
    [InlineData("first/test/First.Tests.Shared/Shared.cs")]
    [InlineData("first/Directory.Build.props")]
    [InlineData("Directory.Packages.props")]
    [InlineData("Axiotypic.slnx")]
    [InlineData("global.json")]
    [InlineData("eng/Version.props")]
    [InlineData("eng/test/Axiotypic.Engineering.Tests/TestSelectionTests.cs")]
    [InlineData(".github/workflows/build.yml")]
    [InlineData(".github/workflows/full.yml")]
    [InlineData(".github/workflows/samples.yml")]
    public void SelectsEveryTestIfItCannotTell(string path)
    {
        Assert.Equal(TestSelection.List(_checkout), TestSelection.SelectChanged(_checkout, ["docs/a.fsx", path]));
        Assert.Equal(4, TestSelection.List(_checkout).Count);
    }

    /// <summary>The sample tests cover a change to code. Only a clean checkout shows that a program names what it needs.</summary>
    [Theory]
    [InlineData("second/samples/Tour/Program.cs", true)]
    [InlineData("second/src/Second/Second.fsproj", true)]
    [InlineData("first/src/First/First.csproj", true)]
    [InlineData("first/Directory.Build.props", true)]
    [InlineData("first/src/First/Extra.targets", true)]
    [InlineData("Directory.Packages.props", true)]
    [InlineData("eng/src/Axiotypic.Analyzers/Rule.cs", true)]
    [InlineData("eng/samples/Sample.fs", true)]
    [InlineData(".github/workflows/samples.yml", true)]
    [InlineData("first/src/First/First.cs", false)]
    [InlineData("second/src/Second/Second.fs", false)]
    [InlineData("first/test/First.Tests/First.Tests.csproj", false)]
    [InlineData("first/test/First.Tests/Reference.cs", false)]
    [InlineData("third/benchmarks/Third.Benchmarks/Program.cs", false)]
    [InlineData("docs/design-graph.fsx", false)]
    public void RunsSamplesFromACleanCheckoutOnlyIfTheirBuildCanChange(string path, bool expected)
    {
        Assert.Equal(expected ? ["second"] : [], TestSelection.SelectSamples(_checkout, ["first/src/First/First.cs", path]));
    }

    [Fact]
    public void SelectsTheTestsOfEachChangedFile()
    {
        Assert.Equal(
            $"{EngineeringTests},First.Tests,Samples.Tests",
            Select("first/test/First.Tests/Test.cs", "second/samples/Tour/Tour.csproj"));
        Assert.Equal(EngineeringTests, Select());
    }

    /// <summary>The first change affects no test at the new path of the file that it moves, only at the old one.</summary>
    [Fact]
    public void ReadsTheChangesFromGitAndLeavesOutProse()
    {
        _directory.Write("second/src/Second/Second.fs", "module Second");
        _directory.Write("first/src/First/README.md", "First");
        _directory.Write("docs/page.md", "A page");
        _directory.Write("first/src/First/AnalyzerReleases.Shipped.md", "; Shipped");
        var repository = new GitRepository(_directory.Path);
        repository.Commit("1.0.0");

        _directory.Write("first/src/First/README.md", "First, with more words");
        _directory.Write("site/page.qmd", "Another page");
        _directory.Write("cspell.config.yaml", "words: [axiotypic]");
        File.Move(_checkout.PathTo("second", "src", "Second", "Second.fs"), _checkout.PathTo("docs", "Second.fs"));
        repository.Commit("1.0.0");
        Assert.Equal($"{EngineeringTests},Second.Tests,Samples.Tests", Names(TestSelection.SelectSince(_checkout, "HEAD^1")));
        Assert.Empty(TestSelection.SelectSamplesSince(_checkout, "HEAD^1"));

        _directory.Write("first/src/First/AnalyzerReleases.Shipped.md", "; Shipped, with a rule");
        repository.Commit("1.0.0");
        Assert.Equal(TestSelection.List(_checkout), TestSelection.SelectSince(_checkout, "HEAD^1"));

        _directory.Write("docs/page.md", "A page, with more words");
        repository.Commit("1.0.0");
        Assert.Equal(EngineeringTests, Names(TestSelection.SelectSince(_checkout, "HEAD^1")));

        Rejected.With("Cannot compare HEAD with missing.", () => TestSelection.SelectSince(_checkout, "missing"));
    }

    /// <summary>A change to the page alone must reach the tests that read it.</summary>
    [Theory]
    [Trait("Tier", "Functional")]
    [InlineData("docs/data-frame-json.md", "Axiotypic.DataFrames.Tests")]
    [InlineData("content/Guide.md", "Axiotypic.Content.Guide.Tests")]
    [InlineData("content/src/Axiotypic.Content/README.md", "Axiotypic.Content.FSharp.Tests")]
    [InlineData("core/src/Axiotypic.Core/README.md", EngineeringTests)]
    [InlineData("content/test/Axiotypic.Content.Tests/Pages/EveryBlock.md", "Axiotypic.Content.Tests")]
    [InlineData("plot/eng/Color-scales.md", "Axiotypic.Plot.Tests")]
    [InlineData("values/Units-and-missing-values.md", "Axiotypic.Values.Tests")]
    [InlineData("site/examples/_trip-times.md", "Axiotypic.Content.Samples.Tests")]
    [InlineData("site/examples/_route.md", "Axiotypic.Content.Samples.Tests")]
    public void SelectsTheTestsOfAPageThatTheyRead(string page, string project)
    {
        AddProject("first/test/First.Tests/First.Tests.csproj", $"""<Content Include="../../../{page}" />""");
        _directory.Write(page, "A page");
        var repository = new GitRepository(_directory.Path);
        repository.Commit("1.0.0");

        _directory.Write(page, "A page without a type");
        repository.Commit("1.0.0");
        Assert.Equal($"{EngineeringTests},First.Tests", Names(TestSelection.SelectSince(_checkout, "HEAD^1")));

        var selected = Names(TestSelection.SelectChanged(TemporaryDirectory.Source, [page])).Split(',');
        Assert.Contains(project, selected);
        if (project == EngineeringTests)
        {
            Assert.Single(selected);
        }
    }

    [Theory]
    [InlineData("$(MSBuildThisFileDirectory)../../data/a.txt")]
    [InlineData("../../$(Data)/a.txt")]
    [InlineData("Data/../../../data/a.txt")]
    public void RejectsAPathThatItCannotFollow(string path)
    {
        AddProject("first/src/First/First.csproj", $"""<Content Include="{path}" />""");

        Rejected.With(
            $"first/src/First/First.csproj names {path}.", () => TestSelection.SelectChanged(_checkout, ["docs/a.fsx"]));
    }

    [Fact]
    public void WritesASolutionFilter()
    {
        var file = _checkout.PathTo("artifacts", "ci", "tests.slnf");
        SolutionFile.WriteFilter(_checkout.Root, file, ["first/test/First.Tests/First.Tests.csproj"]);

        var solution = JsonElement.Parse(File.ReadAllText(file)).GetProperty("solution");
        Assert.Equal("../../Axiotypic.slnx", solution.GetProperty("path").GetString());
        Assert.Equal(
            ["first/test/First.Tests/First.Tests.csproj"],
            solution.GetProperty("projects").EnumerateArray().Select(project => project.GetString()));
    }

    /// <summary>In this repository, tests of Numerics and MachineLearning link a file of Bayesian's tests.</summary>
    [Theory]
    [InlineData("numerics/src/Axiotypic.Numerics/Axiotypic.Numerics.csproj", true, true, true)]
    [InlineData("bayesian/test/Axiotypic.Statistics.Bayesian.Tests/UnconvertibleNumber.cs", true, true, true)]
    [InlineData("bayesian/src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj", false, true, false)]
    [InlineData("learning/src/Axiotypic.MachineLearning/Axiotypic.MachineLearning.csproj", false, false, true)]
    public void FollowsTheProjectsOfThisRepository(string path, bool numerics, bool bayesian, bool learning)
    {
        var selected = Names(TestSelection.SelectChanged(TemporaryDirectory.Source, [path])).Split(',');

        Assert.Equal(numerics, selected.Contains("Axiotypic.Numerics.Tests"));
        Assert.Equal(bayesian, selected.Contains("Axiotypic.Statistics.Bayesian.Tests"));
        Assert.Equal(learning, selected.Contains("Axiotypic.MachineLearning.Tests"));
        Assert.DoesNotContain("Axiotypic.Values.Tests", selected);
        Assert.Contains(EngineeringTests, selected);
    }

    /// <summary>
    /// MSBuild lists the projects behind each built test in its .deps.json file. The selection reads the project files
    /// itself, so compare the two. If this fails for tests that you have not built since a change, build the solution.
    /// </summary>
    [Fact]
    public void FindsEveryProjectThatMSBuildReferences()
    {
        var checkout = TemporaryDirectory.Source;
        var configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
        var compared = new List<string>();
        foreach (var test in TestSelection.List(checkout))
        {
            var name = Path.GetFileNameWithoutExtension(test);
            string[] output = [.. Path.GetDirectoryName(test)!.Split(Path.DirectorySeparatorChar, '/'), "bin", configuration, "*"];
            // A project that sets a runtime identifier has one more directory.
            foreach (var file in checkout.Match([.. output, $"{name}.deps.json"])
                .Concat(checkout.Match([.. output, "*", $"{name}.deps.json"])))
            {
                var built = JsonElement.Parse(File.ReadAllText(file)).GetProperty("libraries").EnumerateObject()
                    .Where(library => library.Value.GetProperty("type").GetString() == "project")
                    .Select(library => library.Name.Split('/')[0]);
                var found = TestSelection.FindReferences(checkout, test).Select(Path.GetFileNameWithoutExtension);
                Assert.True(!built.Except(found).Any(), $"{test} also builds from {string.Join(", ", built.Except(found))}.");
                compared.Add(name);
            }
        }

        Assert.Contains(EngineeringTests, compared);
    }

    /// <summary>Both the clean runs and the staged programs depend on selecting the family's sample tests.</summary>
    [Fact]
    public void SampleTestsCoverTheLibrariesThatBothLanguagesUse()
    {
        var checkout = TemporaryDirectory.Source;
        var tests = TestSelection.List(checkout);
        var scripts = checkout.Match("*", "samples", "*", "*.fsx");
        Assert.NotEmpty(scripts);
        foreach (var family in scripts.GroupBy(script => Path.GetRelativePath(checkout.Root, script)
            .Split(Path.DirectorySeparatorChar)[0]))
        {
            var project = Assert.Single(tests, test => test.StartsWith($"{family.Key}/", StringComparison.Ordinal)
                && test.EndsWith(".Samples.Tests.csproj", StringComparison.Ordinal));
            var references = TestSelection.FindReferences(checkout, project)
                .Select(Path.GetFileNameWithoutExtension).ToHashSet(StringComparer.Ordinal);

            // F# scripts also load shared references from the parent directory.
            var fsharp = family.Concat(checkout.Match(family.Key, "samples", "*.fsx")).SelectMany(File.ReadLines);
            foreach (var line in fsharp.Where(line => line.StartsWith("#r \"Axiotypic.", StringComparison.Ordinal)))
            {
                Assert.Contains(Path.GetFileNameWithoutExtension(line.Split('"')[1]), references);
            }

            var csharp = family.SelectMany(script => File.ReadLines(Path.ChangeExtension(script, ".cs")));
            foreach (var line in csharp.Where(line => line.StartsWith("#:project ", StringComparison.Ordinal)))
            {
                Assert.Contains(Path.GetFileNameWithoutExtension(line["#:project ".Length..]), references);
            }
        }
    }

    /// <summary>The CI workflow compares before it installs the SDK, so it cannot ask this code what prose is.</summary>
    [Fact]
    public void TheWorkflowLeavesOutTheSameProse()
    {
        var text = File.ReadAllText(TemporaryDirectory.Source.PathTo(".github", "workflows", "ci.yml"));
        var workflow = string.Join(' ', text.ReplaceLineEndings("\n").Split("\\\n", StringSplitOptions.TrimEntries));

        Assert.Contains(
            $"-- . {string.Join(' ', TestSelection.Prose.Select(prose => $"':!{prose}'"))} &&", workflow, StringComparison.Ordinal);
        Assert.Contains(
            $"-- {string.Join(' ', TestSelection.ProseThatBuildsRead.Select(prose => $"'{prose}'"))}; then",
            workflow,
            StringComparison.Ordinal);
    }

    private static string Names(IEnumerable<string> projects)
    {
        return string.Join(',', projects.Select(Path.GetFileNameWithoutExtension));
    }

    private string Select(params string[] paths)
    {
        return Names(TestSelection.SelectChanged(_checkout, paths));
    }

    private void AddProject(string path, string items = "")
    {
        _directory.Write(path, $"""<Project Sdk="Microsoft.NET.Sdk"><ItemGroup>{items}</ItemGroup></Project>""");
    }
}
