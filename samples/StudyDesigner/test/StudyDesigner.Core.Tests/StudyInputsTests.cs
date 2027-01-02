// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Kinds;

namespace StudyDesigner.Core;

public class StudyInputsTests
{
    [Fact]
    public void NewInputs_NeedOnlyTheGain()
    {
        var problem = Assert.Single(new StudyExample().ToInputs().GetProblems());

        Assert.Equal(nameof(ExpectedGain.Gain), problem.Field);
        Assert.Empty(Examples.Plan.ToInputs().GetProblems());
        Assert.Empty(Examples.Simulation.ToInputs().GetProblems());
    }

    [Fact]
    public void Problems_NameTheFieldToChange()
    {
        Check(Examples.Plan with { Gain = 0 }, nameof(ExpectedGain.Gain));
        Check(Examples.Plan with { StandardDeviation = 0 }, nameof(ExpectedGain.StandardDeviation));
        Check(Examples.Plan with { GainStandardDeviation = double.NaN }, nameof(ExpectedGain.GainStandardDeviation));
        Check(Examples.Plan with { Level = 0.5 }, nameof(TTestInputs.Level));
        Check(Examples.Plan with { Size = 1 }, nameof(TTestInputs.Size));
        Check(Examples.Plan with { Size = 64.5 }, nameof(TTestInputs.Size));
        Check(Examples.Plan with { TargetPercent = 100 }, nameof(TargetChance.TargetPercent));
        Check(Examples.Plan with { TargetPercent = 2.5 }, nameof(TargetChance.TargetPercent));
        Check(Examples.Simulation with { PriorMean = double.NaN }, nameof(BayesianInputs.PriorMean));
        Check(Examples.Simulation with { PriorStandardDeviation = -1 }, nameof(BayesianInputs.PriorStandardDeviation));
        Check(Examples.Simulation with { ClaimAbove = 1 }, nameof(BayesianInputs.ClaimAbove));
        Check(Examples.Simulation with { NarrowWidth = 0 }, nameof(StudyGoals.NarrowWidth));
        Check(Examples.Plan with { Claim = StudyClaim.GainOrLoss, NarrowWidth = 0 }, nameof(StudyGoals.NarrowWidth));
        Check(Examples.Plan with { GainThatMatters = -1 }, nameof(StudyGoals.GainThatMatters));
        Check(Examples.Regression with { GainThatMatters = double.NaN }, nameof(StudyGoals.GainThatMatters));
        Check(Examples.Simulation with { Sizes = "50, many" }, nameof(BayesianInputs.Sizes));
        Check(Examples.Simulation with { Studies = 1 }, nameof(BayesianInputs.Studies));
        Check(Examples.Simulation with { Seed = 1.5 }, nameof(BayesianInputs.Seed));

        static void Check(StudyExample inputs, string field) => Assert.Equal(field, Assert.Single(inputs.ToInputs().GetProblems()).Field);
    }

    // An effect in a causal graph can be the product of several small ones.
    [Fact]
    public void Regression_CanHaveASmallerGain()
    {
        var inputs = Examples.Plan with { Gain = 0.0002, GainStandardDeviation = 0.0001 };
        var regression = Examples.Regression with { Gain = 0.0002, GainStandardDeviation = 0.0001 };

        Assert.Equal(["Enter a gain from 0.001 to 100,000. If lower is better, enter the improvement.", "Enter a number from 0.001 to 100,000."],
            inputs.ToInputs().GetProblems().Select(problem => problem.Message));
        Assert.Empty(regression.ToInputs().GetProblems());
        Assert.StartsWith("Enter a gain above 0", Assert.Single((regression with { Gain = 0 }).ToInputs().GetProblems()).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Problems_LeaveOutFieldsThatThePageHides()
    {
        // A person cannot correct a field that they do not see.
        Assert.Empty((Examples.Plan with { PriorStandardDeviation = 0, Sizes = "", Seed = -1 }).ToInputs().GetProblems());
        Assert.Empty((Examples.Simulation with { Level = 0, Size = 0 }).ToInputs().GetProblems());
        Assert.Empty((Examples.Plan with { GainIsUncertain = false, GainStandardDeviation = 0, GainThatMatters = -1 })
            .ToInputs().GetProblems());
        Assert.Empty((Examples.Plan with { NarrowWidth = 0 }).ToInputs().GetProblems());
        Assert.Empty((Examples.Simulation with { GainThatMatters = -1 }).ToInputs().GetProblems());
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
        Assert.Equal(expected, (Examples.Simulation with { Sizes = text! }).ToMeans().Bayesian.GetSizes());
}
