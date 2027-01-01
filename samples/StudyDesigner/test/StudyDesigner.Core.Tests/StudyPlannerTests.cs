// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics;

namespace StudyDesigner.Core;

public class StudyPlannerTests
{
    // The expected values come from SciPy 1.18.1: power from the noncentral t distribution, and the probability of success from
    // its integral over the gains above zero with quad.
    [Theory]
    [InlineData(StudyDesign.TwoGroups, StudyClaim.GainOnly, 0.025, 64,
        0.80145862336793, 0.6668610062478859, 3.4983588310909934, 0.6476796279065042, 64, 148)]
    [InlineData(StudyDesign.TwoGroups, StudyClaim.GainOnly, 0.05, 40,
        0.7162548686500985, 0.6334121711375327, 3.7222138621382124, 0.5801739365730367, 51, 111)]
    [InlineData(StudyDesign.OneGroup, StudyClaim.GainOnly, 0.025, 40,
        0.8693979112082977, 0.7030747521536737, 3.198155154928837, 0.7290392011379403, 34, 76)]
    [InlineData(StudyDesign.Paired, StudyClaim.GainOnly, 0.025, 40,
        0.8693979112082977, 0.7030747521536737, 3.198155154928837, 0.7290392011379403, 34, 76)]
    [InlineData(StudyDesign.TwoGroups, StudyClaim.GainOrLoss, 0.05, 64,
        0.80145862336793, 0.6668610062478859, 3.4983588310909934, 0.6476796279065042, 64, 148)]
    public void Plan_MatchesTheReference(StudyDesign design, StudyClaim claim, double level, int size, double power, double success,
        double limit, double powerWithLargerSpread, int sizeForPower, int sizeForSuccess)
    {
        var plan = new StudyPlanner().Plan(
            Examples.Plan with { Design = design, Claim = claim, Level = level, Size = size }, TestContext.Current.CancellationToken);

        // The power of a two-sided test also counts false losses. With 64 per group there are about 2 in a million.
        var tolerance = claim == StudyClaim.GainOnly ? 1e-9 : 1e-5;
        Assert.Equal(power, plan.Planned.Power, tolerance);
        Assert.Equal(powerWithLargerSpread, plan.PowerWithLargerSpread, tolerance);
        Assert.Equal(success, plan.ProbabilityOfSuccess!.Value, 1e-9);
        Assert.Equal(limit, plan.CriticalEstimate, 1e-9);
        Assert.Equal(sizeForPower, plan.SizeForPower.Size);
        Assert.Equal(sizeForSuccess, plan.SizeForSuccess!.Value.Size);
        Assert.Equal(0.0477903522728147, plan.ShareBelowZero, 1e-12);
        Assert.Equal((8, 12), (plan.SmallerSpread, plan.LargerSpread));
    }

    // The expected values come from SciPy 1.18.1 in the same way, but the standard error is not the same in every study. It is 7.969
    // divided by the square root of a value with a chi-squared distribution with 147 degrees of freedom, and each result is an average
    // over those values. On average, the squared standard error is 7.969 squared divided by 145. The t test has 146 degrees of freedom.
    [Fact]
    public void Regression_MatchesTheReference()
    {
        var plan = new StudyPlanner().Plan(Examples.Regression, TestContext.Current.CancellationToken);

        Assert.Equal(0.8511812558921719, plan.Planned.Power, 1e-9);
        Assert.Equal((150, 146), (plan.Planned.Size, plan.Planned.DegreesOfFreedom));
        Assert.Equal(1.3079961657902501, plan.CriticalEstimate, 1e-9);
        Assert.Equal(1.08900090963205, plan.Planned.Exaggeration, 1e-9);
        Assert.Equal(1.864360336282319, plan.SmallestGain, 1e-9);
        Assert.Equal(0.7084082817719584, plan.PowerWithLargerSpread, 1e-9);
        Assert.Equal(0.7186470910392945, plan.ProbabilityOfSuccess!.Value, 1e-9);
        Assert.Equal(132, plan.SizeForPower.Size);
        Assert.Equal(230, plan.SizeForSuccess!.Value.Size);
        Assert.Equal(0.9772498680518208, plan.SizeForSuccess.Value.Ceiling, 1e-12);

        // With two other variables, a study of fewer than six people has no t test.
        Assert.Equal(6, plan.BySize[0].Size);
    }

    // In a small study it matters most that the standard error is not the same every time. The values are from SciPy again.
    [Theory]
    [InlineData(StudyClaim.GainOnly, 0.0974730149348409)]
    [InlineData(StudyClaim.GainOrLoss, 0.05727006063062786)]
    public void SmallRegression_MatchesTheReference(StudyClaim claim, double power)
    {
        var plan = new StudyPlanner().Plan(Examples.Regression with { Claim = claim, Size = 12 }, TestContext.Current.CancellationToken);

        Assert.Equal(power, plan.Planned.Power, 1e-9);
        if (claim == StudyClaim.GainOnly)
        {
            Assert.Equal(3.1284813229573847, plan.Planned.Exaggeration, 1e-9);
            Assert.Equal(0.10868495082086084, plan.ProbabilityOfSuccess!.Value, 1e-9);
        }
    }

    [Fact]
    public void Regression_CanBeOutOfReach()
    {
        var plan = new StudyPlanner().Plan(
            Examples.Regression with { TargetPercent = 98, Gain = 0.001, GainStandardDeviation = 0.001 }, TestContext.Current.CancellationToken);

        Assert.Equal(PlannedSizeStatus.OutOfReach, plan.SizeForSuccess!.Value.Status);
        Assert.Equal(PlannedSizeStatus.LargestSizeTooSmall, plan.SizeForPower.Status);
        Assert.Null(plan.SizeForPower.Size);
    }

    [Fact]
    public void Curves_GoThroughThePlannedStudy()
    {
        var plan = new StudyPlanner().Plan(Examples.Plan, TestContext.Current.CancellationToken);

        Assert.Equal(2, plan.BySize[0].Size);
        Assert.True(plan.BySize[^1].Size >= 148);
        Assert.Equal(plan.BySize.OrderBy(point => point.Size), plan.BySize);

        // Both curves rise, so the planned chance is between those of the two nearest sizes.
        var after = plan.BySize.First(point => point.Size >= 64);
        var before = plan.BySize.Last(point => point.Size <= 64);
        Assert.InRange(plan.Planned.Power, before.Power, after.Power);
        Assert.InRange(plan.ProbabilityOfSuccess!.Value, before.Success!.Value, after.Success!.Value);
    }

    [Fact]
    public void PlausibleGains_AddUpToTheProbabilityOfSuccess()
    {
        var plan = new StudyPlanner().Plan(Examples.Plan, TestContext.Current.CancellationToken);

        // The trapezoidal rule over the curve that the chart fills. The curve leaves out 0.07% of the gains.
        var found = plan.PlausibleGains.Zip(plan.PlausibleGains.Skip(1), (first, second) =>
            (second.Gain - first.Gain) * (first.Found + second.Found) / 2).Sum();
        Assert.Equal(plan.ProbabilityOfSuccess!.Value, found, 0.001);
        Assert.All(plan.PlausibleGains, point => Assert.InRange(point.Found, 0, point.Density));
    }

    [Fact]
    public void Target_CanBeOutOfReach()
    {
        var plan = new StudyPlanner().Plan(Examples.Plan with { TargetPercent = 98 }, TestContext.Current.CancellationToken);

        Assert.Equal(PlannedSizeStatus.OutOfReach, plan.SizeForSuccess!.Value.Status);
        Assert.Equal(1 - 0.0477903522728147, plan.SizeForSuccess.Value.Ceiling, 1e-9);
        Assert.Equal(130, plan.SizeForPower.Size);
    }

    [Fact]
    public void CertainGain_HasNoProbabilityOfSuccess()
    {
        var plan = new StudyPlanner().Plan(
            Examples.Plan with { GainIsUncertain = false }, TestContext.Current.CancellationToken);

        Assert.Null(plan.ProbabilityOfSuccess);
        Assert.Null(plan.SizeForSuccess);
        Assert.Empty(plan.PlausibleGains);
        Assert.All(plan.BySize, point => Assert.Null(point.Success));
    }

    [Fact]
    public void KeptResults_AreThoseOfANewPlanner()
    {
        // Each input differs from the one before it in one value, so a result that is kept for too long shows up.
        var inputs = Examples.Plan;
        StudyInputs[] steps =
        [
            inputs, inputs with { Size = 65 }, inputs with { Size = 400 }, inputs, inputs with { TargetPercent = 90 },
            inputs with { Level = 0.05 }, inputs with { Gain = 6 }, inputs with { GainStandardDeviation = 2 },
            inputs with { StandardDeviation = 12 }, inputs with { Claim = StudyClaim.GainOrLoss },
            inputs with { Design = StudyDesign.Paired }, inputs with { GainIsUncertain = false }, inputs,
        ];
        var kept = new StudyPlanner();
        foreach (var step in steps)
        {
            var (first, second) = (kept.Plan(step, TestContext.Current.CancellationToken),
                new StudyPlanner().Plan(step, TestContext.Current.CancellationToken));
            Assert.Equal(second.SizeForPower.Size, first.SizeForPower.Size);
            Assert.Equal(second.SizeForPower.Probability, first.SizeForPower.Probability);
            Assert.Equal(second.SizeForSuccess?.Size, first.SizeForSuccess?.Size);
            Assert.Equal(second.SizeForSuccess?.Probability, first.SizeForSuccess?.Probability);
            Assert.Equal(second.BySize, first.BySize);
        }
    }

    [Fact]
    public void Plan_RefusesInputsThatAreNotComplete()
    {
        var planner = new StudyPlanner();

        Assert.Throws<ArgumentException>(() => planner.Plan(new StudyInputs(), TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(() => planner.Plan(Examples.Simulation, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Plan_Stops()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();

        Assert.Throws<OperationCanceledException>(() => new StudyPlanner().Plan(Examples.Plan, source.Token));
    }
}
