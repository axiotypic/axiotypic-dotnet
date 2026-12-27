// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Xml.Linq;

namespace Axiotypic.Engineering.Tests;

public class SolutionFormatterTests
{
    [Fact]
    public void BuildsEveryAnalyzerAndGeneratorInDebugAndFormatsEveryCSharpProject()
    {
        var checkout = TemporaryDirectory.Source;
        var calls = new List<string[]>();

        var result = SolutionFormatter.Run(checkout.Root, ["--verify-no-changes"], arguments =>
        {
            calls.Add(arguments);
            if (arguments[0] != "format")
            {
                return 0;
            }

            Assert.Equal(["format", arguments[1], "--verify-no-changes"], arguments);
            var filter = JsonElement.Parse(File.ReadAllText(arguments[1])).GetProperty("solution");
            var projects = XDocument.Load(checkout.PathTo("Axiotypic.slnx")).Descendants("Project")
                .Attributes("Path").Select(path => path.Value).Where(path => path.EndsWith(".csproj", StringComparison.Ordinal));
            Assert.Equal(projects, filter.GetProperty("projects").EnumerateArray().Select(path => path.GetString()));
            return 2;
        });

        Assert.Equal(2, result);
        Assert.Equal("format", calls[^1][0]);
        Assert.False(File.Exists(calls[^1][1]));
        // Check the naming convention against the projects themselves.
        var components = checkout.Match("*", "src", "*", "*.csproj")
            .Where(project => XDocument.Load(project).Descendants("IsRoslynComponent").Any(value => (bool)value))
            .ToArray();
        Assert.NotEmpty(components);
        Assert.Equal(components.Length, calls.Count(call => call[1].EndsWith(".csproj", StringComparison.Ordinal)));
        foreach (var component in components)
        {
            var project = Path.GetRelativePath(checkout.Root, component).Replace('\\', '/');
            Assert.Contains(calls, call => call is ["build", var path, "--configuration", "Debug", ..] && path == project);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public void BuildsEachReferencedFSharpLibraryOnceAndStopsOnFailure(int exitCode)
    {
        using var directory = new TemporaryDirectory();
        directory.Write("Axiotypic.slnx", """
            <Solution>
              <Project Path="Sample.Generators.csproj" />
              <Project Path="test/First.csproj" />
              <Project Path="test/Second.csproj" />
              <Project Path="src/Library.fsproj" />
              <Project Path="test/Other.fsproj" />
            </Solution>
            """);
        directory.Write("Sample.Generators.csproj", "<Project />");
        directory.Write("test/First.csproj", """
            <Project><ItemGroup>
              <ProjectReference Include="../src/Library.fsproj" />
              <ProjectReference Include="Other.fsproj" ReferenceOutputAssembly="false" />
            </ItemGroup></Project>
            """);
        directory.Write("test/Second.csproj", """
            <Project><ItemGroup><ProjectReference Include="..\src\Library.fsproj" /></ItemGroup></Project>
            """);

        var calls = new List<string[]>();
        var result = SolutionFormatter.Run(directory.Path, [], arguments =>
        {
            calls.Add(arguments);
            return arguments[1] == "src/Library.fsproj" ? exitCode : 0;
        });

        Assert.Equal(exitCode, result);
        Assert.Equal(["build", "src/Library.fsproj", "--configuration", "Debug", "-p:RunAnalyzers=false"], calls[1]);
        Assert.Equal(exitCode == 0 ? 3 : 2, calls.Count);
        Assert.Equal(exitCode == 0 ? "format" : "build", calls[^1][0]);
    }

    [Fact]
    [Trait("Tier", "Functional")]
    public void RemovesAnUnusedImportButKeepsTheOneForTheFSharpLibrary()
    {
        using var directory = new TemporaryDirectory();
        var file = WriteMixedSolution(directory);

        Assert.Equal(0, SolutionFormatter.Run(directory.Path, ["--diagnostics", "IDE0005"]));
        AssertImports(file);
    }

    [Fact]
    [Trait("Tier", "Functional")]
    public void DirectFormatterAnalyzesTheCallerAfterADebugBuild()
    {
        using var directory = new TemporaryDirectory();
        var file = WriteMixedSolution(directory);
        Command.RunDotNet(directory.Path, "build", "Axiotypic.slnx", "-p:RunAnalyzers=false");

        Command.RunDotNet(directory.Path, "format", "Axiotypic.slnx", "--diagnostics", "IDE0005");

        AssertImports(file);
    }

    [Fact]
    [Trait("Tier", "Functional")]
    public void DirectFormatterSkipsAnalysisWhenTheFSharpBuildIsMissingOrStale()
    {
        using var directory = new TemporaryDirectory();
        var file = WriteMixedSolution(directory);
        Command.RunDotNet(directory.Path, "restore", "Axiotypic.slnx");
        CheckSkipped();

        Command.RunDotNet(directory.Path, "build", "Axiotypic.slnx", "--no-restore", "-p:RunAnalyzers=false");
        var source = Path.Combine(directory.Path, "src", "Library.fs");
        File.SetLastWriteTimeUtc(source, DateTime.UtcNow.AddMinutes(1));
        CheckSkipped();

        void CheckSkipped()
        {
            var result = Command.Capture(
                directory.Path, "dotnet", "format", "Axiotypic.slnx", "--no-restore", "--diagnostics", "IDE0005");
            Assert.Equal(0, result.ExitStatus.ExitCode);
            var source = File.ReadAllText(file);
            Assert.Contains("using System.Buffers.Binary;", source, StringComparison.Ordinal);
            Assert.Contains("using Measures;", source, StringComparison.Ordinal);
        }
    }

    [Fact]
    [Trait("Tier", "Functional")]
    public void NormalAndDesignTimeBuildsKeepTheFSharpProjectAndReferencePath()
    {
        using var directory = new TemporaryDirectory();
        _ = WriteMixedSolution(directory);
        Command.RunDotNet(directory.Path, "build", "Axiotypic.slnx", "-p:RunAnalyzers=false");
        foreach (var designTime in new[] { "false", "true" })
        {
            string AfterCompile(string project, string query)
            {
                var result = Command.Capture(directory.Path, "dotnet", "msbuild", project, "-t:Compile", query,
                    $"-p:DesignTimeBuild={designTime}", "-p:ProvideCommandLineArgs=true", "-p:SkipCompilerExecution=true",
                    "-p:BuildProjectReferences=false");
                Assert.Equal(0, result.ExitStatus.ExitCode);
                return result.StandardOutput.Trim();
            }

            Assert.Contains("Library.fsproj", AfterCompile("caller/Example.Generators.csproj", "-getItem:ProjectReference"),
                StringComparison.Ordinal);
            var path = AfterCompile("src/Library.fsproj", "-getProperty:TargetRefPath");
            Assert.True(File.Exists(path), path);
        }
    }

    private static void AssertImports(string file)
    {
        var formatted = File.ReadAllText(file);
        Assert.DoesNotContain("using System.Buffers.Binary;", formatted, StringComparison.Ordinal);
        Assert.Contains("using Measures;", formatted, StringComparison.Ordinal);
    }

    private static string WriteMixedSolution(TemporaryDirectory directory)
    {
        directory.Write("Axiotypic.slnx", """
            <Solution>
              <Project Path="src/Library.fsproj" />
              <Project Path="caller/Example.Generators.csproj" />
            </Solution>
            """);
        directory.Write("src/Library.fsproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>$(LibraryTargetFrameworks)</TargetFramework><IsPackable>false</IsPackable></PropertyGroup>
              <ItemGroup><Compile Include="Library.fs" /></ItemGroup>
            </Project>
            """);
        directory.Write("src/Library.fs", "module Measures.Units\nlet count = 42\n");
        directory.Write("caller/Example.Generators.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>$(LibraryTargetFrameworks)</TargetFramework><IsPackable>false</IsPackable></PropertyGroup>
              <ItemGroup><ProjectReference Include="../src/Library.fsproj" /></ItemGroup>
            </Project>
            """);
        return directory.Write("caller/Example.cs", """
            using System.Buffers.Binary;
            using Measures;

            public static class Example
            {
                public static int Count => Units.count;
            }
            """);
    }

    [Fact]
    public void StopsAtTheFirstFailedBuild()
    {
        var calls = 0;
        var result = SolutionFormatter.Run(TemporaryDirectory.Source.Root, [], arguments =>
        {
            Assert.Equal("build", arguments[0]);
            calls++;
            return 3;
        });

        Assert.Equal(3, result);
        Assert.Equal(1, calls);
    }

    [Fact]
    public void RefusesToFormatIfItFindsNoGenerators()
    {
        using var directory = new TemporaryDirectory();
        directory.Write("Axiotypic.slnx", """<Solution><Project Path="Example.csproj" /></Solution>""");

        var result = SolutionFormatter.Run(directory.Path, [], _ => throw new InvalidOperationException());

        Assert.NotEqual(0, result);
    }
}
