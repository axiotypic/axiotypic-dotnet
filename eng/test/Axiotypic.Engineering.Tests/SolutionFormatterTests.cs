// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml.Linq;

namespace Axiotypic.Engineering.Tests;

public class SolutionFormatterTests
{
    [Fact]
    public void BuildsEveryGeneratorInDebugBeforeFormatting()
    {
        var checkout = TemporaryDirectory.Source;
        var calls = new List<string[]>();

        var result = SolutionFormatter.Run(checkout.Root, ["--verify-no-changes"], arguments =>
        {
            calls.Add(arguments);
            return arguments[0] == "format" ? 2 : 0;
        });

        Assert.Equal(2, result);
        Assert.Equal(["format", "Axiotypic.slnx", "--verify-no-changes"], calls[^1]);
        // Check the naming convention against the projects themselves.
        var generators = checkout.Match("*", "src", "*", "*.csproj")
            .Where(project => XDocument.Load(project).Descendants("IsRoslynComponent").Any(value => (bool)value))
            .ToArray();
        Assert.NotEmpty(generators);
        Assert.Equal(generators.Length + 1, calls.Count);
        foreach (var generator in generators)
        {
            var project = Path.GetRelativePath(checkout.Root, generator).Replace('\\', '/');
            Assert.Contains(calls, call => call is ["build", var path, "--configuration", "Debug", ..] && path == project);
        }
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
