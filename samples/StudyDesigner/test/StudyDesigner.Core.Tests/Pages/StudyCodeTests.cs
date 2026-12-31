// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Simulation;

namespace StudyDesigner.Core.Pages;

/// <summary>Runs the programs that the page shows, and compares what they print with the page.</summary>
[Trait("Tier", "Functional")]
public sealed class StudyCodeTests : IDisposable
{
    private readonly ShownProgram _program = new();

    public void Dispose() => _program.Dispose();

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

    [Theory]
    [InlineData(StudyClaim.GainOnly, true)]
    [InlineData(StudyClaim.GainOrLoss, true)]
    [InlineData(StudyClaim.GainOnly, false)]
    public async Task Regression_PrintsTheNumbersOfThePage(StudyClaim claim, bool isUncertain)
    {
        var inputs = Examples.Regression with { Claim = claim, Level = 0.05, GainIsUncertain = isUncertain };
        var plan = new StudyPlanner().Plan(inputs, TestContext.Current.CancellationToken);
        var tiles = PlanPage.Create(plan).Tiles;
        string[] expected =
        [
            "Power: " + tiles[0].Value, $"Exaggeration: {tiles[3].Value.TrimEnd('\u00d7')}", $"Size for the target power: {plan.SizeForPower.Size}",
        ];

        Assert.Equal(
            isUncertain
                ? [.. expected, "Probability of success: " + tiles[1].Value, $"Size for the target success: {plan.SizeForSuccess!.Value.Size}"]
                : expected,
            await RunAsync(inputs));
    }

    [Theory]
    [InlineData(StudyDesign.TwoGroups, true)]
    [InlineData(StudyDesign.OneGroup, false)]
    public async Task Simulation_PrintsTheNumbersOfThePage(StudyDesign design, bool isUncertain)
    {
        var inputs = Examples.Simulation with { Design = design, GainIsUncertain = isUncertain, Sizes = "20", Studies = 20 };
        var size = PosteriorSimulation.Run(
            inputs, 20, new(), Environment.ProcessorCount, TestContext.Current.CancellationToken);
        SimulatedShare?[] shares = [size.FalseClaims, size.Claims, size.Success];

        Assert.Equal(shares.OfType<SimulatedShare>().Select(share => $"{ShareText.Value(share)} ({ShareText.Interval(share)})"),
            (await RunAsync(inputs)).Select(line => line[(line.LastIndexOf(": ", StringComparison.Ordinal) + 2)..]));
    }

    private Task<string[]> RunAsync(StudyInputs inputs) => _program.RunAsync(StudyCode.Create(inputs));
}
