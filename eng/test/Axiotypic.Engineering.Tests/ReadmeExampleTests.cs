// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering.Tests;

public class ReadmeExampleTests
{
    private static readonly string[] _readme =
    [
        "# Title", "```mermaid", "flowchart LR", "```", "```csharp", "using System;", "", "var a = 1;", "```", "Prose.",
        "```csharp", "Console.WriteLine(a);", "```", "```shell", "dotnet run", "```",
    ];

    private static readonly string[] _sample =
        ["#:project A.csproj", "// A license.", "", "using System;", "", "var a = 1;", "", "Console.WriteLine(a);"];

    [Fact]
    public void AcceptsBlocksThatHoldTheCodeOfTheSample()
    {
        Assert.Null(ReadmeExample.FindDifference(_readme, _sample));
    }

    [Fact]
    public void NamesTheLinesThatDiffer()
    {
        string[] readme = [.. _readme.Select(line => line == "var a = 1;" ? "var a = 2;" : line)];

        Assert.Equal(
            "Line 8 of the README is \"var a = 2;\", but line 6 of the sample is \"var a = 1;\".",
            ReadmeExample.FindDifference(readme, _sample));
    }

    [Fact]
    public void NamesTheLineThatTheReadmeLeavesOut()
    {
        Assert.Equal(
            "The README leaves out line 9 of the sample: \"a++;\".",
            ReadmeExample.FindDifference(_readme, [.. _sample, "a++;"]));
    }

    [Fact]
    public void NamesTheLineThatTheSampleDoesNotHave()
    {
        Assert.Equal(
            "The sample does not have line 12 of the README: \"Console.WriteLine(a);\".",
            ReadmeExample.FindDifference(_readme, _sample[..^1]));
    }

    [Theory]
    [InlineData("```cs")]
    [InlineData("```csharp title")]
    [InlineData("~~~csharp")]
    public void RejectsABlockThatItCannotRead(string fence)
    {
        string[] readme = [.. _readme.Select(line => line == "```csharp" ? fence : line)];

        Assert.Equal(
            "The README leaves out line 4 of the sample: \"using System;\".",
            ReadmeExample.FindDifference(readme, _sample));
    }

    [Fact]
    public void RejectsASampleWithNoStart()
    {
        Assert.Equal(
            "The sample has no using directive, so its code has no start.",
            ReadmeExample.FindDifference(_readme, ["// A license."]));
    }
}
