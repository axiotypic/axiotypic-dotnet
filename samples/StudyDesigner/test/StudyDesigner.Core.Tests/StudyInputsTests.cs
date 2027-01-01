// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core;

public class StudyInputsTests
{
    [Fact]
    public void NewInputs_NeedOnlyTheGain()
    {
        var problem = Assert.Single(new StudyInputs().GetProblems());

        Assert.Equal(nameof(StudyInputs.Gain), problem.Field);
        Assert.Empty(Examples.Plan.GetProblems());
        Assert.Empty(Examples.Simulation.GetProblems());
    }

    [Fact]
    public void Problems_NameTheFieldToChange()
    {
        Check(Examples.Plan with { Gain = 0 }, nameof(StudyInputs.Gain));
        Check(Examples.Plan with { StandardDeviation = 0 }, nameof(StudyInputs.StandardDeviation));
        Check(Examples.Plan with { GainStandardDeviation = double.NaN }, nameof(StudyInputs.GainStandardDeviation));
        Check(Examples.Plan with { Level = 0.5 }, nameof(StudyInputs.Level));
        Check(Examples.Plan with { Size = 1 }, nameof(StudyInputs.Size));
        Check(Examples.Plan with { Size = 64.5 }, nameof(StudyInputs.Size));
        Check(Examples.Plan with { TargetPercent = 100 }, nameof(StudyInputs.TargetPercent));
        Check(Examples.Plan with { TargetPercent = 2.5 }, nameof(StudyInputs.TargetPercent));
        Check(Examples.Simulation with { PriorMean = double.NaN }, nameof(StudyInputs.PriorMean));
        Check(Examples.Simulation with { PriorStandardDeviation = -1 }, nameof(StudyInputs.PriorStandardDeviation));
        Check(Examples.Simulation with { ClaimAbove = 1 }, nameof(StudyInputs.ClaimAbove));
        Check(Examples.Simulation with { NarrowWidth = 0 }, nameof(StudyInputs.NarrowWidth));
        Check(Examples.Simulation with { Sizes = "50, many" }, nameof(StudyInputs.Sizes));
        Check(Examples.Simulation with { Studies = 1 }, nameof(StudyInputs.Studies));
        Check(Examples.Simulation with { Seed = 1.5 }, nameof(StudyInputs.Seed));

        static void Check(StudyInputs inputs, string field) => Assert.Equal(field, Assert.Single(inputs.GetProblems()).Field);
    }

    // An effect in a causal graph can be the product of several small ones.
    [Fact]
    public void Regression_CanHaveASmallerGain()
    {
        var inputs = Examples.Plan with { Gain = 0.0002, GainStandardDeviation = 0.0001 };
        var regression = Examples.Regression with { Gain = 0.0002, GainStandardDeviation = 0.0001 };

        Assert.Equal(["Enter a gain from 0.001 to 100,000. If lower is better, enter the improvement.", "Enter a number from 0.001 to 100,000."],
            inputs.GetProblems().Select(problem => problem.Message));
        Assert.Empty(regression.GetProblems());
        Assert.StartsWith("Enter a gain above 0", Assert.Single((regression with { Gain = 0 }).GetProblems()).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Problems_LeaveOutFieldsThatThePageHides()
    {
        // A person cannot correct a field that they do not see.
        Assert.Empty((Examples.Plan with { PriorStandardDeviation = 0, Sizes = "", Seed = -1 }).GetProblems());
        Assert.Empty((Examples.Simulation with { Level = 0, Size = 0 }).GetProblems());
        Assert.Empty((Examples.Plan with { GainIsUncertain = false, GainStandardDeviation = 0 }).GetProblems());
    }

    [Theory]
    [InlineData("50, 70, 90", new[] { 50, 70, 90 })]
    [InlineData("90,50 , 50,", new[] { 50, 90 })]
    [InlineData("", new int[0])]
    [InlineData(null, new int[0])]
    [InlineData("1", new int[0])]
    [InlineData("1001", new int[0])]
    [InlineData("50 70", new int[0])]
    [InlineData("-50", new int[0])]
    [InlineData("10, 20, 30, 40, 50, 60, 70", new int[0])]
    public void Sizes_ComeFromTheText(string? text, int[] expected) =>
        Assert.Equal(expected, (Examples.Simulation with { Sizes = text! }).GetSizes());
}
