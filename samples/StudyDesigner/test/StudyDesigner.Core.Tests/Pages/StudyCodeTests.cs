// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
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
    [InlineData(StudyClaim.GainOnly, true, false, 150)]
    [InlineData(StudyClaim.GainOrLoss, true, false, 150)]
    [InlineData(StudyClaim.GainOnly, false, false, 150)]
    [InlineData(StudyClaim.GainOnly, true, true, 150)]
    [InlineData(StudyClaim.GainOrLoss, true, true, 12)]
    public async Task Regression_PrintsTheNumbersOfThePage(StudyClaim claim, bool isUncertain, bool lowersOutcome, int size)
    {
        var inputs = Examples.Regression with
        {
            Regression = Examples.Regression.Regression! with { LowersOutcome = lowersOutcome },
            Claim = claim,
            Level = 0.05,
            GainIsUncertain = isUncertain,
            Size = size,
        };
        Assert.Equal(lowersOutcome, StudyCode.Create(inputs).Contains("effect: -2,", StringComparison.Ordinal));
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

    // SciPy gives the size of 468, and 1,037,873 people for the first gain. The second gain is above zero with a probability of
    // 97.7%, so no size reaches 99%.
    [Theory]
    [InlineData(0.00275, 0.001, 80, "over 1,000,000", "over 1,000,000")]
    [InlineData(2, 1, 99, "468", "none")]
    public async Task RegressionWithoutASize_SaysWhy(double gain, double spread, double target, string forPower, string forSuccess)
    {
        var inputs = Examples.Regression with
        {
            Regression = new("T", "Y", [], 1),
            Gain = gain,
            GainStandardDeviation = spread,
            StandardDeviation = gain < 1 ? 1 : 10,
            TargetPercent = target,
        };
        var plan = new StudyPlanner().Plan(inputs, TestContext.Current.CancellationToken);

        Assert.Equal([$"Size for the target power: {forPower}", $"Size for the target success: {forSuccess}"],
            (await RunAsync(inputs)).Where(line => line.StartsWith("Size", StringComparison.Ordinal)));
        Assert.Equal(forPower == "468" ? 468 : null, plan.SizeForPower.Size);
        Assert.Null(plan.SizeForSuccess!.Value.Size);
    }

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

    private Task<string[]> RunAsync(StudyInputs inputs) => _program.RunAsync(StudyCode.Create(inputs));
}
