// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics;
using Axiotypic.Statistics.Distributions;
using StudyDesigner.Core.Planning;

namespace StudyDesigner.Core;

public class StudyPlannerTests
{
    public static TheoryData<string> SharedCases => [.. StudyPlanCase.All.Select(example => example.Name)];

    [Theory]
    [MemberData(nameof(SharedCases))]
    [Trait("Tier", "Slow")]
    public void Plan_MatchesTheSharedCase(string name)
    {
        var example = StudyPlanCase.All.Single(example => example.Name == name);
        var inputs = example.Inputs;
        var plan = new StudyPlanner().Plan(inputs, TestContext.Current.CancellationToken);

        Dictionary<string, object?> actual = new()
        {
            ["standardError"] = plan.Planned.StandardError,
            ["degreesOfFreedom"] = plan.Planned.DegreesOfFreedom,
            ["criticalEstimate"] = plan.CriticalEstimate,
            ["power"] = plan.Planned.Power,
            ["wrongSignRate"] = plan.Planned.WrongSignRate,
            ["exaggeration"] = plan.Planned.Exaggeration,
            ["smallestGain"] = plan.SmallestGain,
            ["powerWithLargerSpread"] = plan.PowerWithLargerSpread,
            ["probabilityOfSuccess"] = plan.ProbabilityOfSuccess,
            ["shareBelowZero"] = plan.ShareBelowZero,
        };
        var isOneSided = inputs.Claim == StudyClaim.GainOnly;
        var test = CreateTest(isOneSided ? AlternativeHypothesis.Greater : AlternativeHypothesis.TwoSided, inputs.Level);
        var successTest = CreateTest(AlternativeHypothesis.Greater, isOneSided ? inputs.Level : inputs.Level / 2);
        AddSize("sizeForPower", plan.SizeForPower, size => test.GetPower(size, inputs.Gain));
        AddSize("sizeForSuccess", plan.SizeForSuccess, size => successTest.GetProbabilityOfSuccess(
            size, new NormalDistribution(inputs.Gain, inputs.GainStandardDeviation)));
        example.Check(actual);

        void AddSize(string field, PlannedSize? needed, Func<int, double> getProbability)
        {
            if (needed is not { } found)
            {
                actual[field] = null;
                return;
            }

            // Check the study that is one smaller too, so that the size is the first one that is large enough. It can be larger than
            // the planner accepts as an input.
            double? oneSmaller = null;
            if (found.Size is { } size && size > StudyPlanCase.SmallestSize)
            {
                oneSmaller = getProbability(size - 1);
                Assert.True(oneSmaller < found.Target);
            }

            Assert.Equal(found.Size is not null, found.Probability >= found.Target);
            Assert.Equal(StudyPlanCase.LargestSize, found.LargestSize);
            actual[$"{field}.status"] = found.Status;
            actual[$"{field}.size"] = found.Size;
            actual[$"{field}.probability"] = found.Probability;
            actual[$"{field}.probabilityOneSmaller"] = oneSmaller;
            actual[$"{field}.ceiling"] = found.Ceiling;
        }

        PlannedTTest CreateTest(AlternativeHypothesis alternative, double level) => inputs.Design switch
        {
            StudyDesign.TwoGroups => PlannedTTest.TwoSample(inputs.StandardDeviation, alternative, level),
            StudyDesign.Paired => PlannedTTest.Paired(inputs.StandardDeviation, alternative, level),
            _ => PlannedTTest.OneSample(inputs.StandardDeviation, alternative, level),
        };
    }

    [Fact]
    public void SharedCases_CoverEveryKindOfPlanAndResult()
    {
        var inputs = StudyPlanCase.All.Select(example => example.Inputs).ToList();

        Assert.Equal(6, inputs.Select(input => (input.Design, input.Claim)).Distinct().Count());
        Assert.Equal(6, inputs.Select(input => (input.Design, input.GainIsUncertain)).Distinct().Count());
        Assert.Equal(
            [PlannedSizeStatus.Found, PlannedSizeStatus.LargestSizeTooSmall, PlannedSizeStatus.OutOfReach],
            StudyPlanCase.All.SelectMany(example => example.Statuses).Distinct().Order());
    }

    [Fact]
    public void OtherSpreads_AreAFifthSmallerAndLarger()
    {
        var plan = new StudyPlanner().Plan(Examples.Plan, TestContext.Current.CancellationToken);

        Assert.Equal((8, 12), (plan.SmallerSpread, plan.LargerSpread));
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
