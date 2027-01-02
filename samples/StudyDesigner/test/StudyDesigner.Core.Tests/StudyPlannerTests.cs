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
        var plan = inputs.ToPlan();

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
            ["shareTooSmall"] = plan.ShareTooSmall,
            ["probabilityOfNarrowInterval"] = plan.ProbabilityOfNarrowInterval,
        };
        var isOneSided = inputs.Claim == StudyClaim.GainOnly;
        var test = CreateTest(isOneSided ? AlternativeHypothesis.Greater : AlternativeHypothesis.TwoSided, inputs.Level);
        var successTest = CreateTest(AlternativeHypothesis.Greater, isOneSided ? inputs.Level : inputs.Level / 2);
        AddSize("sizeForPower", plan.SizeForPower, size => test.GetPower(size, inputs.Gain));
        AddSize("sizeForSuccess", plan.SizeForSuccess, size => successTest.GetProbabilityOfSuccess(
            size, new NormalDistribution(inputs.Gain, inputs.GainStandardDeviation), inputs.GainThatMatters));
        AddSize("sizeForNarrowInterval", plan.SizeForNarrowInterval, size => test.GetProbabilityOfWidth(size, inputs.NarrowWidth));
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
        var plan = Examples.Plan.ToPlan();

        Assert.Equal((8, 12), (plan.SmallerSpread, plan.LargerSpread));
    }

    // The expected values come from SciPy 1.18.1 in the same way, but the standard error is not the same in every study. It is 7.969
    // divided by the square root of a value with a chi-squared distribution with 147 degrees of freedom, and each result is an average
    // over those values. On average, the squared standard error is 7.969 squared divided by 145. The t test has 146 degrees of freedom.
    [Fact]
    public void Regression_MatchesTheReference()
    {
        var plan = Examples.Regression.ToPlan();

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
        var plan = (Examples.Regression with { Claim = claim, Size = 12 }).ToPlan();

        Assert.Equal(power, plan.Planned.Power, 1e-9);
        if (claim == StudyClaim.GainOnly)
        {
            Assert.Equal(3.1284813229573847, plan.Planned.Exaggeration, 1e-9);
            Assert.Equal(0.10868495082086084, plan.ProbabilityOfSuccess!.Value, 1e-9);
        }
    }

    // SciPy again. It averages the chi-squared probability of a narrow interval over the variation of the cause, which needs no F
    // distribution.
    [Theory]
    [InlineData(150, 3, 5.532099481826542e-07, 0.9586518410771161, 0.69541097590432)]
    [InlineData(12, 12, 0.04787747518816476, 0.48206786992585593, 0.10324500632178192)]
    public void RegressionGoals_MatchTheReference(int size, double width, double wrongSign, double narrow, double success)
    {
        var plan = (Examples.Regression with
        {
            Claim = StudyClaim.GainOrLoss,
            Level = 0.05,
            Size = size,
            GainThatMatters = 1,
            NarrowWidth = width,
        }).ToPlan();

        Assert.Equal(wrongSign, plan.Planned.WrongSignRate, 1e-9);
        Assert.Equal(narrow, plan.ProbabilityOfNarrowInterval!.Value, 1e-9);
        Assert.Equal(success, plan.ProbabilityOfSuccess!.Value, 1e-9);
        Assert.Equal(0.8413447460685429, plan.SizeForSuccess!.Value.Ceiling, 1e-12);
        Assert.Equal(0.15865525393145707, plan.ShareTooSmall, 1e-12);
        if (width == 3)
        {
            Assert.Equal(132, plan.SizeForNarrowInterval!.Value.Size);
        }
    }

    // Small studies of a small gain, where a claim in the wrong direction is likely. Each one draws people and tests them.
    [Theory]
    [InlineData(StudyDesign.TwoGroups, 10)]
    [InlineData(StudyDesign.Regression, 12)]
    [Trait("Tier", "Slow")]
    public void WrongDirection_AgreesWithSimulatedStudies(StudyDesign design, int size)
    {
        const int studies = 200_000;
        var inputs = Examples.Plan with
        {
            Design = design,
            Regression = new("T", "Y", [], 1),
            Claim = StudyClaim.GainOrLoss,
            Level = 0.05,
            Gain = 1.5,
            Size = size,
            NarrowWidth = design == StudyDesign.Regression ? 13 : 18,
        };
        var plan = inputs.ToPlan();
        var noise = new NormalDistribution(0, inputs.StandardDeviation);
        var report = Assert.Single(StudySimulation.Run([size], studies, seed: 2368,
            (people, random) => new SimulatedStudy<(double[] First, double[] Second)>(design == StudyDesign.Regression
                ? (new NormalDistribution(0, 1).Sample(people, random), noise.Sample(people, random))
                : (noise.Sample(people, random), noise.Sample(people, random)), inputs.Gain),
            (data, _, _) => design == StudyDesign.Regression ? Regress(data.First, data.Second) : Compare(data.First, data.Second),
            cancellationToken: TestContext.Current.CancellationToken));

        var results = report.Outcomes.Select(outcome => outcome.Result).ToList();
        Assert.Equal(0, report.Failed);
        var claims = results.Count(result => result.PValue <= inputs.Level);
        CheckShare(plan.Planned.WrongSignRate, results.Count(result => result.PValue <= inputs.Level && result.Estimate < 0), claims);
        CheckShare(plan.Planned.Power, claims, studies);
        CheckShare(plan.ProbabilityOfNarrowInterval!.Value, results.Count(result => result.Width <= inputs.NarrowWidth), studies);
        Assert.InRange(plan.Planned.WrongSignRate, 0.1, 0.4);

        static void CheckShare(double exact, int count, int all) =>
            Assert.Equal(exact, (double)count / all, 4 * double.Sqrt(exact * (1 - exact) / all));

        (double Estimate, double PValue, double Width) Compare(double[] usual, double[] changed)
        {
            var difference = changed.Average() + inputs.Gain - usual.Average();
            var variance = (SumOfSquares(usual) + SumOfSquares(changed)) / (2 * (size - 1));
            return Test(difference, double.Sqrt(2 * variance / size), 2 * (size - 1));
        }

        (double Estimate, double PValue, double Width) Regress(double[] cause, double[] error)
        {
            var outcome = cause.Zip(error, (x, e) => (inputs.Gain * x) + e).ToArray();
            var (meanOfCause, meanOfOutcome) = (cause.Average(), outcome.Average());
            var ofCause = SumOfSquares(cause);
            var slope = cause.Zip(outcome, (x, y) => (x - meanOfCause) * (y - meanOfOutcome)).Sum() / ofCause;
            var left = cause.Zip(outcome, (x, y) => y - meanOfOutcome - (slope * (x - meanOfCause))).Sum(rest => rest * rest);
            return Test(slope, double.Sqrt(left / (size - 2) / ofCause), size - 2);
        }

        (double Estimate, double PValue, double Width) Test(double estimate, double error, int degrees)
        {
            var t = new StudentTDistribution(degrees);
            return (estimate, 2 * t.UpperProbability(double.Abs(estimate) / error), 2 * t.UpperQuantile(inputs.Level / 2) * error);
        }

        static double SumOfSquares(double[] values)
        {
            var mean = values.Average();
            return values.Sum(value => (value - mean) * (value - mean));
        }
    }

    [Fact]
    public void OneSidedTest_HasNoWidth()
    {
        var plan = Examples.Plan.ToPlan();

        Assert.Null(plan.ProbabilityOfNarrowInterval);
        Assert.Null(plan.SizeForNarrowInterval);
        Assert.Equal(0, plan.Planned.WrongSignRate);
        Assert.All(plan.BySize, point => Assert.Null(point.Narrow));
    }

    [Fact]
    public void Regression_CanBeOutOfReach()
    {
        var plan = (Examples.Regression with { TargetPercent = 98, Gain = 0.001, GainStandardDeviation = 0.001 }).ToPlan();

        Assert.Equal(PlannedSizeStatus.OutOfReach, plan.SizeForSuccess!.Value.Status);
        Assert.Equal(PlannedSizeStatus.LargestSizeTooSmall, plan.SizeForPower.Status);
        Assert.Null(plan.SizeForPower.Size);
    }

    [Fact]
    public void Curves_GoThroughThePlannedStudy()
    {
        var plan = Examples.Plan.ToPlan();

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
    public void PlausibleGains_AddUpToTheProbabilityOfSuccess() =>
        Assert.All(new[] { 0.0, 2, 5, 20 }, CheckPlausibleGains);

    private static void CheckPlausibleGains(double matters)
    {
        var plan = (Examples.Plan with { GainThatMatters = matters }).ToPlan();

        // The trapezoidal rule over the curve that the chart fills. The curve leaves out 0.07% of the gains.
        var found = plan.PlausibleGains.Zip(plan.PlausibleGains.Skip(1), (first, second) =>
            (second.Gain - first.Gain) * (first.Found + second.Found) / 2).Sum();
        Assert.Equal(plan.ProbabilityOfSuccess!.Value, found, 0.001);
        Assert.All(plan.PlausibleGains, point => Assert.InRange(point.Found, 0, point.Density));
        Assert.All(plan.PlausibleGains.Where(point => point.Gain <= matters), point => Assert.Equal(0, point.Found));
    }

    [Fact]
    public void CertainGain_HasNoProbabilityOfSuccess()
    {
        var plan = (Examples.Plan with { GainIsUncertain = false }).ToPlan();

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
        StudyExample[] steps =
        [
            inputs, inputs with { Size = 65 }, inputs with { Size = 400 }, inputs, inputs with { TargetPercent = 90 },
            inputs with { Level = 0.05 }, inputs with { Gain = 6 }, inputs with { GainStandardDeviation = 2 },
            inputs with { StandardDeviation = 12 }, inputs with { Claim = StudyClaim.GainOrLoss },
            inputs with { Claim = StudyClaim.GainOrLoss, NarrowWidth = 6 }, inputs with { GainThatMatters = 2 },
            inputs with { Design = StudyDesign.Paired }, inputs with { GainIsUncertain = false }, inputs,
        ];
        var kept = new StudyPlanner();
        foreach (var step in steps)
        {
            var (first, second) = (kept.Plan(step.ToTTest(), TestContext.Current.CancellationToken), step.ToPlan());
            Assert.Equal(second.SizeForPower.Size, first.SizeForPower.Size);
            Assert.Equal(second.SizeForPower.Probability, first.SizeForPower.Probability);
            Assert.Equal(second.SizeForSuccess?.Size, first.SizeForSuccess?.Size);
            Assert.Equal(second.SizeForSuccess?.Probability, first.SizeForSuccess?.Probability);
            Assert.Equal(second.SizeForNarrowInterval?.Size, first.SizeForNarrowInterval?.Size);
            Assert.Equal(second.BySize, first.BySize);
        }
    }

    [Fact]
    public void Plan_RefusesInputsThatAreNotComplete()
    {
        Assert.Throws<ArgumentException>(() => new StudyExample().ToPage());
        Assert.Throws<InvalidOperationException>(() => new StudyExample().ToTTest());
        Assert.Throws<InvalidOperationException>(() => Examples.Simulation.ToPage());
    }

    [Fact]
    public void Plan_Stops()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();

        Assert.Throws<OperationCanceledException>(() => new StudyPlanner().Plan(Examples.Plan.ToTTest(), source.Token));
    }
}
