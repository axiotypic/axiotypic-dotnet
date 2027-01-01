// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.RegularExpressions;
using Axiotypic.Testing;
using StudyDesigner.Core.Simulation;

namespace StudyDesigner.Core.Pages;

/// <summary>Runs the programs that the page shows, and compares what they print with the page.</summary>
[Trait("Tier", "Functional")]
public sealed class StudyCodeTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("study-designer-");

    public void Dispose() => _directory.Delete(recursive: true);

    [Fact]
    public async Task OneSidedPlan_PrintsTheNumbersOfThePage() => Assert.Equal(
        [
            "Power: 80.1%", "Exaggeration: 1.12", "Size for the target power: 64", "Probability of success: 66.7%",
            "Size for the target success: 148", "Highest possible success: 95.2%",
        ],
        await RunAsync(Examples.Plan));

    [Fact]
    public async Task TwoSidedPairedPlan_PrintsTheNumbersOfThePage()
    {
        var inputs = Examples.Plan with
        {
            Design = StudyDesign.Paired,
            Claim = StudyClaim.GainOrLoss,
            Level = 0.05,
            Size = 40,
            TargetPercent = 98,
        };
        var tiles = PlanPage.Create(new StudyPlanner().Plan(inputs, TestContext.Current.CancellationToken)).Tiles;
        var lines = await RunAsync(inputs);

        Assert.Equal("Power: " + tiles[0].Value, lines[0]);
        Assert.Equal("Probability of success: " + tiles[1].Value, lines[3]);
        Assert.Equal("Size for the target success: none", lines[4]);
    }

    [Fact]
    public async Task CertainPlan_PrintsTheNumbersOfThePage() => Assert.Equal(
        ["Power: 80.1%", "Exaggeration: 1.12", "Size for the target power: 64", "Smallest gain it finds: 4.99"],
        await RunAsync(Examples.Plan with { GainIsUncertain = false }));

    [Fact]
    public async Task PlanThatNeedsTooMany_SaysWhereTheSearchStopped()
    {
        var lines = await RunAsync(Examples.Plan with { Gain = 0.01, GainStandardDeviation = 0.005 });

        Assert.Equal(["Size for the target power: over 1,000,000", "Size for the target success: over 1,000,000"],
            lines.Where(line => line.StartsWith("Size", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(StudyDesign.TwoGroups, true, 20, false)]
    [InlineData(StudyDesign.OneGroup, false, 20, false)]
    [InlineData(StudyDesign.TwoGroups, true, 2, true)]
    public async Task Simulation_PrintsTheNumbersOfThePage(StudyDesign design, bool isUncertain, int people, bool hasMissing)
    {
        var inputs = Examples.Simulation with
        {
            Design = design,
            GainIsUncertain = isUncertain,
            Sizes = people.ToString(CultureInfo.InvariantCulture),
            Studies = 20,
        };
        var size = PosteriorSimulation.Run(
            inputs, people, new(), Environment.ProcessorCount, TestContext.Current.CancellationToken);
        SimulatedShare?[] shares = [size.FalseClaims, size.Claims, size.Success];
        var lines = (await RunAsync(inputs)).Select(line => line[(line.LastIndexOf(": ", StringComparison.Ordinal) + 2)..])
            .Select(line => line.Split(", ")).ToArray();

        Assert.Equal(shares.OfType<SimulatedShare>().Select(Describe), lines.Select(line => line[0]));
        Assert.Equal(hasMissing, size.WithoutAnswer > 0);
        Assert.Equal(size.WithoutAnswer, lines.Where(line => line.Length > 1)
            .Sum(line => int.Parse(line[1].Split(' ')[0], CultureInfo.InvariantCulture)));

        static string Describe(SimulatedShare share) => share.Lowest == share.Highest
            ? $"{ShareText.Value(share)} ({ShareText.Interval(share)})"
            : $"{share.Lowest.ToString("P1", StudyText.Culture)} to {share.Highest.ToString("P1", StudyText.Culture)} ({ShareText.Interval(share)})";
    }

    private async Task<string[]> RunAsync(StudyInputs inputs)
    {
        // The program gets the libraries of this build in place of the published packages. It is outside the repository, so that
        // it has only the settings of a new project.
        var code = StudyCode.Create(inputs);
        Assert.Matches(new Regex("^#:package Axiotypic\\."), code);
        await File.WriteAllTextAsync(Path.Combine(_directory.FullName, "Program.cs"), string.Join('\n', code.Split('\n').Skip(1)),
            TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(_directory.FullName, "Directory.Build.props"), $"""
            <Project>
              <PropertyGroup><PublishAot>false</PublishAot><InvariantGlobalization>true</InvariantGlobalization></PropertyGroup>
              <ItemGroup>
                <Reference Include="{Path.Combine(AppContext.BaseDirectory, "Axiotypic.*.dll")}" />
                <Reference Include="{Path.Combine(AppContext.BaseDirectory, "System.Numerics.Tensors.dll")}" />
              </ItemGroup>
            </Project>
            """, TestContext.Current.CancellationToken);

        var result = await SampleProgram.RunAsync("dotnet", SampleProgram.DefaultLimit, TestContext.Current.CancellationToken,
            "run", "--file", Path.Combine(_directory.FullName, "Program.cs"));
        result.EnsureSuccess();

        // The invariant culture writes "80.1 %".
        return [.. result.StandardOutput.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Replace(" %", "%", StringComparison.Ordinal))];
    }
}
