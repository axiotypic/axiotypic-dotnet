// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>
/// Checks planned t-tests against SciPy's noncentral t distribution, printed tables and simulations of
/// <see cref="TTest"/>. Effects are in units of a standard deviation of one unless a test says otherwise.
/// </summary>
public sealed class PlannedTTestTests
{
    private static readonly NormalDistribution s_effects = new(0.5, 0.3);

    [Theory]
    [InlineData(64, 0.5, 0.801459557922254)]
    [InlineData(20, 1.0, 0.86895302772399)]
    [InlineData(5, 0.2, 0.059042634253653)]
    public void TwoSamplePower_MatchesTheReference(int size, double effect, double expected)
    {
        Assert.Equal(expected, PlannedTTest.TwoSample(1).GetPower(size, effect), 1e-12);
        Assert.Equal(expected, PlannedTTest.TwoSample(1).GetPower(size, -effect), 1e-12);
        Assert.Equal(expected, PlannedTTest.TwoSample(250).GetPower(size, 250 * effect), 1e-12);
    }

    [Theory]
    [InlineData(20, 0.5, 0.05, AlternativeHypothesis.TwoSided, 0.56450441843902)]
    [InlineData(20, 0.5, 0.05, AlternativeHypothesis.Greater, 0.695149338244341)]
    [InlineData(20, -0.5, 0.01, AlternativeHypothesis.Less, 0.401803463870151)]
    [InlineData(2, 1.5, 0.05, AlternativeHypothesis.TwoSided, 0.132952124157027)]
    [InlineData(12, -0.8, 0.005, AlternativeHypothesis.TwoSided, 0.303294620523599)]
    public void OneSampleAndPairedPower_MatchTheReference(
        int size, double effect, double level, AlternativeHypothesis alternative, double expected)
    {
        Assert.Equal(expected, PlannedTTest.OneSample(1, alternative, level).GetPower(size, effect), 1e-12);
        Assert.Equal(expected, PlannedTTest.Paired(1, alternative, level).GetPower(size, effect), 1e-12);
    }

    [Theory]
    [InlineData(20, 0.5, 33)]
    [InlineData(20, 0.8, 69)]
    [InlineData(64, 0.2, 20)]
    [InlineData(64, 0.5, 80)]
    [InlineData(80, 0.5, 88)]
    [InlineData(100, 0.4, 80)]
    [InlineData(100, 0.5, 94)]
    public void TwoSamplePower_MatchesCohensPrintedTable(int size, double effect, double percent)
    {
        // Cohen (1988), Table 2.3.5. Cohen gives its accuracy as one or two points.
        Assert.Equal(percent, 100 * PlannedTTest.TwoSample(1).GetPower(size, effect), 2.0);
    }

    [Fact]
    public void Power_IsTheLevel_WithNoEffect()
    {
        foreach (var alternative in Enum.GetValues<AlternativeHypothesis>())
        {
            foreach (var level in new[] { 1e-12, 0.001, 0.05, 0.49 })
            {
                foreach (var size in new[] { 2, 3, 30, 1_000_000, int.MaxValue })
                {
                    var power = PlannedTTest.TwoSample(3, alternative, level).GetPower(size, 0);
                    Assert.Equal(level, power, 1e-11 * level);
                }
            }
        }
    }

    [Fact]
    public void Power_ReachesItsLimits_ForExtremeEffects()
    {
        var upward = PlannedTTest.OneSample(1, AlternativeHypothesis.Greater);

        Assert.Equal(1.0, upward.GetPower(2, double.MaxValue));
        Assert.Equal(0.0, upward.GetPower(2, -double.MaxValue));
        Assert.Equal(1.0, PlannedTTest.OneSample(double.Epsilon).GetPower(9, 1));
        Assert.Equal(0.05, PlannedTTest.OneSample(double.MaxValue).GetPower(9, 1), 1e-12);
    }

    [Fact]
    public void Result_GivesTheRisksOfAStudyOfASmallEffect()
    {
        var result = PlannedTTest.TwoSample(10).GetResult(size: 20, effect: 2);

        Assert.Equal(0.094567327617303, result.Power, 1e-12);
        Assert.Equal(0.052730864706878, result.WrongSignRate, 1e-12);
        Assert.Equal(3.76740231852206, result.Exaggeration, 1e-11);

        var mirror = PlannedTTest.TwoSample(10).GetResult(size: 20, effect: -2);
        Assert.Equal(result, mirror with { Effect = 2 });
    }

    [Fact]
    public void Result_HoldsEverythingItWasCalculatedFrom()
    {
        var result = PlannedTTest.Paired(4, AlternativeHypothesis.Less, 0.01).GetResult(25, -1.5);

        Assert.Equal("Paired t-test, one-sided (less), level 0.01, standard deviation 4", result.Test);
        Assert.Equal(25, result.Size);
        Assert.Equal(-1.5, result.Effect);
        Assert.Equal(0.8, result.StandardError, 1e-15);
        Assert.Equal(24, result.DegreesOfFreedom);
        Assert.Equal(AlternativeHypothesis.Less, result.Alternative);
        Assert.Equal(0.01, result.Level);
        Assert.Equal(PlannedTTest.Paired(4, AlternativeHypothesis.Less, 0.01).GetPower(25, -1.5), result.Power);

        string[] parts = [result.Test, "Size = 25", "DegreesOfFreedom = 24", "Alternative = Less"];
        var text = result.ToString();
        Assert.All(parts, part => Assert.Contains(part, text, StringComparison.Ordinal));
    }

    [Fact]
    public void Text_DoesNotDependOnTheCulture()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            Assert.Equal(
                "Two-sample t-test, two-sided, level 0.05, standard deviation 2.5", PlannedTTest.TwoSample(2.5).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void WrongSignRateAndExaggeration_AreUndefined_WithNoEffect()
    {
        var result = PlannedTTest.TwoSample(1).GetResult(30, 0);

        Assert.Equal(0.05, result.Power, 1e-13);
        Assert.Equal(double.NaN, result.WrongSignRate);
        Assert.Equal(double.NaN, result.Exaggeration);
    }

    [Fact]
    public void WrongSignRate_IsZeroOrOne_ForAOneSidedTest()
    {
        var upward = PlannedTTest.TwoSample(1, AlternativeHypothesis.Greater);

        Assert.Equal(0.0, upward.GetResult(30, 0.3).WrongSignRate);
        Assert.Equal(1.0, upward.GetResult(30, -0.3).WrongSignRate);
        Assert.True(upward.GetPower(30, -0.3) < 0.05);
    }

    [Theory]
    [InlineData(1, -0.1, 12.10070602876592)]
    [InlineData(1, -1e6, 1.999999999993988e-12)]
    [InlineData(20, -8, 0.1739585914256052)]
    [InlineData(20, -40, 0.01230884155118814)]
    [InlineData(5412, -36.8, 0.05359697591493612)]
    [InlineData(1e6, -1e4, 0.0001940948932224789)]
    [InlineData(1e15, -12, 0.1692400361452261)]
    public void Exaggeration_KeepsItsDigits_WhereASignificantEstimateIsVeryUnlikely(double degrees, double effect, double expected)
    {
        // The values are ratios of integrals with 40 digits from mpmath. In four cases the power rounds to zero.
        var upward = PlannedTTest.FromStandardError(effect, 1, degrees, AlternativeHypothesis.Greater, 0.025);
        var downward = PlannedTTest.FromStandardError(-effect, 1, degrees, AlternativeHypothesis.Less, 0.025);

        Assert.Equal(expected, upward.Exaggeration, 1e-13 * expected);
        Assert.Equal(1.0, upward.WrongSignRate);
        Assert.Equal((upward.Exaggeration, 1.0), (downward.Exaggeration, downward.WrongSignRate));
    }

    [Theory]
    [InlineData(double.Epsilon)]
    [InlineData(1e-310)]
    [InlineData(1e300)]
    public void Plans_DoNotDependOnTheUnits(double unit)
    {
        var (plain, scaled) = (PlannedTTest.OneSample(1), PlannedTTest.OneSample(unit));

        Assert.Equal(plain.GetPower(9, 0), scaled.GetPower(9, 0));
        Assert.Equal(plain.GetPower(9, 2), scaled.GetPower(9, 2 * unit));
        Assert.Equal(10, scaled.FindSize(0.8, unit).Size);
        Assert.Equal(plain.GetResult(9, 2).Exaggeration, scaled.GetResult(9, 2 * unit).Exaggeration);
        Assert.Equal(plain.GetProbabilityOfWidth(9, 1), scaled.GetProbabilityOfWidth(9, unit));
    }

    [Theory]
    [InlineData(2.8, 1.0, 0.7995568714349, 1.21084262281e-6, 1.125218781788)]
    [InlineData(0.1, 3.3, 0.0501051952301, 0.464637741968, 77.156668876574)]
    [InlineData(0.3, 3.3, 0.0509472432041, 0.395304105390, 25.743047548513)]
    [InlineData(1.0, 3.3, 0.0605844626379, 0.195066857066, 7.7955635399716)]
    [InlineData(2.0, 8.1, 0.0570129406349, 0.239617654455, 9.5366275940348)]
    public void FromStandardError_MatchesTheExamplesOfGelmanAndCarlin(
        double effect, double standardError, double power, double wrongSign, double exaggeration)
    {
        // These are the inputs of the examples in Gelman and Carlin (2014), with values from SciPy's normal distribution.
        // The paper rounds its inputs and simulates the exaggeration. For the last four it prints 46%, 40%, 19% and 24% for
        // the wrong sign, and 77, 25, 8 and 9.7 for the exaggeration.
        var result = PlannedTTest.FromStandardError(effect, standardError);

        Assert.Equal(power, result.Power, 1e-10);
        Assert.Equal(wrongSign, result.WrongSignRate, 1e-10);
        Assert.Equal(exaggeration, result.Exaggeration, 1e-9 * exaggeration);
        Assert.Null(result.Size);
        Assert.Equal(double.PositiveInfinity, result.DegreesOfFreedom);
    }

    [Fact]
    public void FromStandardError_AgreesWithAPlanOfTheSameStudy()
    {
        var test = PlannedTTest.TwoSample(10, level: 0.01);
        var planned = test.GetResult(20, 6);
        var known = PlannedTTest.FromStandardError(6, planned.StandardError, 38, level: 0.01);

        Assert.Equal(planned, known with { Test = planned.Test, Size = 20 });
    }

    [Fact]
    public void FindSize_GivesTheFirstSizeThatReachesTheTarget()
    {
        var test = PlannedTTest.TwoSample(10);

        foreach (var (target, effect) in new[] { (0.8, 5.0), (0.9, 5.0), (0.9, -5.0), (0.051, 5.0), (0.8, 200.0), (0.99, 0.2) })
        {
            var plan = test.FindSize(target, effect);
            var size = plan.Size!.Value;

            Assert.Equal(PlannedSizeStatus.Found, plan.Status);
            Assert.Equal(test.GetPower(size, effect), plan.Probability);
            Assert.True(plan.Probability >= target);
            Assert.True(size == 2 || test.GetPower(size - 1, effect) < target);
        }

        // statsmodels gives 63.77 and 85.03 for the same two questions.
        Assert.Equal(64, test.FindSize(0.8, 5).Size);
        Assert.Equal(86, test.FindSize(0.9, 5).Size);
    }

    [Fact]
    public void FindSize_SaysWhetherALargerStudyWouldHelp()
    {
        var upward = PlannedTTest.TwoSample(10, AlternativeHypothesis.Greater);

        var tooSmall = PlannedTTest.TwoSample(10).FindSize(0.8, 5, largestSize: 63);
        Assert.Equal(PlannedSizeStatus.LargestSizeTooSmall, tooSmall.Status);
        Assert.Null(tooSmall.Size);
        Assert.Equal(63, tooSmall.LargestSize);
        Assert.Equal(PlannedTTest.TwoSample(10).GetPower(63, 5), tooSmall.Probability);
        Assert.Equal(1.0, tooSmall.Ceiling);
        Assert.Equal(64, PlannedTTest.TwoSample(10).FindSize(0.8, 5, largestSize: 64).Size);

        foreach (var plan in new[] { upward.FindSize(0.8, -5), upward.FindSize(0.8, 0), PlannedTTest.TwoSample(10).FindSize(0.8, 0) })
        {
            Assert.Equal(PlannedSizeStatus.OutOfReach, plan.Status);
            Assert.Null(plan.Size);
            Assert.Equal(0.05, plan.Ceiling);
            Assert.True(plan.Probability <= 0.05 + 1e-12);
        }
    }

    [Fact]
    public void FindSize_SaysWhetherAnUncertainEffectCanReachTheTarget()
    {
        var test = PlannedTTest.TwoSample(1, AlternativeHypothesis.Greater, 0.025);

        var found = test.FindSize(0.8, s_effects);
        Assert.Equal((148, PlannedSizeStatus.Found), (found.Size!.Value, found.Status));
        Assert.Equal(0.8001539263922, found.Probability, 1e-9);
        Assert.Equal(0.952209647727185, found.Ceiling, 1e-14);
        Assert.Same(s_effects, found.Effects);
        Assert.Null(found.Effect);
        Assert.Equal(651, test.FindSize(0.9, s_effects).Size);

        // A twentieth of these effects are below zero, so no study can find a gain with a probability of 96%.
        var outOfReach = test.FindSize(0.96, s_effects);
        Assert.Equal(PlannedSizeStatus.OutOfReach, outOfReach.Status);
        Assert.Null(outOfReach.Size);
        Assert.True(outOfReach.Probability < outOfReach.Ceiling);

        var tooSmall = test.FindSize(0.9, s_effects, largestSize: 650);
        Assert.Equal(PlannedSizeStatus.LargestSizeTooSmall, tooSmall.Status);
        Assert.Equal(0.899963188558466, tooSmall.Probability, 1e-9);
    }

    [Theory]
    [InlineData(64, 0.0, 0.666861006247886)]
    [InlineData(147, 0.0, 0.799367897083919)]
    [InlineData(651, 0.0, 0.900017128559553)]
    [InlineData(64, 0.1, 0.664646610277555)]
    public void ProbabilityOfSuccess_MatchesAnIntegralOverTheEffect(int size, double relevant, double expected)
    {
        var upward = PlannedTTest.TwoSample(1, AlternativeHypothesis.Greater, 0.025);
        var downward = PlannedTTest.TwoSample(1, AlternativeHypothesis.Less, 0.025);

        Assert.Equal(expected, upward.GetProbabilityOfSuccess(size, s_effects, relevant), 1e-9);
        Assert.Equal(
            expected, downward.GetProbabilityOfSuccess(size, new NormalDistribution(-0.5, 0.3), -relevant), 1e-9);
    }

    [Fact]
    public void ProbabilityOfSuccess_CountsOnlyEffectsInTheDirectionOfTheTest()
    {
        var test = PlannedTTest.TwoSample(1, AlternativeHypothesis.Greater, 0.025);

        // Half of these effects are gains. Significant results where there is no gain add to the rate of claims but are not
        // successes.
        Assert.Equal(0.198973565969165, test.GetProbabilityOfSuccess(100, new NormalDistribution(0, 0.3)), 1e-9);
        Assert.True(test.GetProbabilityOfSuccess(1_000_000, new NormalDistribution(0, 0.3)) < 0.5);

        // None of these effects is one.
        var losses = new TriangularDistribution(-3, -2, -1);
        Assert.Equal(0.0, test.GetProbabilityOfSuccess(100, losses));
        Assert.Equal(PlannedSizeStatus.OutOfReach, test.FindSize(0.1, losses).Status);
    }

    [Fact]
    public void ProbabilityOfSuccess_ApproachesThePower_AsTheEffectBecomesCertain()
    {
        var test = PlannedTTest.TwoSample(1, AlternativeHypothesis.Greater, 0.025);

        foreach (var size in new[] { 10, 64, 1_000 })
        {
            Assert.Equal(
                test.GetPower(size, 0.3), test.GetProbabilityOfSuccess(size, new NormalDistribution(0.3, 1e-6)), 1e-8);
        }
    }

    [Fact]
    public void ProbabilityOfSuccess_ApproachesItsCeiling_ForAVeryWideRangeOrALargeStudy()
    {
        // The power is a step at a very small probability here.
        var test = PlannedTTest.TwoSample(1, AlternativeHypothesis.Greater, 0.025);

        Assert.Equal(0.5, test.GetProbabilityOfSuccess(50, new NormalDistribution(0, 1e6)), 1e-6);
        Assert.Equal(1.0, test.GetProbabilityOfSuccess(50, new HalfNormalDistribution(1e6)), 1e-6);

        // In a large study a significant result is certain except for effects of a few standard errors. Near zero the density
        // of the effect is constant, so the chance that is lost is that density times the integral of Φ(c - d) over d.
        const double Critical = 1.959963984540054;
        var normal = NormalDistribution.Standard;
        var lost = (Critical * normal.CumulativeProbability(Critical)) + normal.Density(Critical);
        var expected = 1.0 - (Math.Sqrt(2.0 / Math.PI) * Math.Sqrt(2.0 / 1_000_000) * lost);
        Assert.Equal(expected, test.GetProbabilityOfSuccess(1_000_000, new HalfNormalDistribution(1)), 1e-7);
    }

    [Fact]
    public void FindSize_IsRight_WhereFewEffectsHaveAPowerBetweenZeroAndOne()
    {
        // With this many values, the power climbs from zero to one within a thousandth of the range of the effect. The
        // probabilities are integrals with 20 digits from mpmath.
        var test = PlannedTTest.OneSample(1, AlternativeHypothesis.Greater);
        var effects = new NormalDistribution(1.285, 1);

        Assert.Equal(0.89980881768005359, test.GetProbabilityOfSuccess(135_054, effects), 1e-13);
        Assert.Equal(0.89999999978965211, test.GetProbabilityOfSuccess(233_673, effects), 1e-13);
        Assert.Equal(233_674, test.FindSize(0.9, effects).Size);
    }

    [Theory]
    [InlineData(10_000, 5, 3, 0.9420421299944559)]
    [InlineData(1_000_000, 5, 3, 0.9512771644768581)]
    [InlineData(10_000, 50, 30, 0.9512771197138068)]
    [InlineData(20, -9, 4, 0.0009528177359733214)]
    public void ProbabilityOfSuccess_MatchesTheReference_InBothDirections(
        int size, double mean, double standardDeviation, double expected)
    {
        // The values are integrals over the effect and the sample's standard deviation with 16 digits from mpmath.
        var upward = PlannedTTest.TwoSample(10, AlternativeHypothesis.Greater, 0.025);
        var downward = PlannedTTest.TwoSample(10, AlternativeHypothesis.Less, 0.025);

        foreach (var success in new[]
        {
            upward.GetProbabilityOfSuccess(size, new NormalDistribution(mean, standardDeviation)),
            downward.GetProbabilityOfSuccess(size, new NormalDistribution(-mean, standardDeviation)),
        })
        {
            Assert.Equal(expected, success, 1e-11 * expected);
        }
    }

    [Fact]
    public void FindSize_CanReachAnAveragePowerOverTheEffectsThatCount()
    {
        var test = PlannedTTest.TwoSample(1, AlternativeHypothesis.Greater, 0.025);
        var chance = s_effects.UpperProbability(0);

        Assert.Equal(111, test.FindSize(0.8 * chance, s_effects).Size);
        Assert.Equal(277, test.FindSize(0.9 * chance, s_effects).Size);
    }

    [Fact]
    public void PlannedSize_HoldsEverythingItWasCalculatedFrom()
    {
        var test = PlannedTTest.OneSample(2, AlternativeHypothesis.Less, 0.01);
        var losses = new NormalDistribution(-1, 0.5);
        const string Description = "One-sample t-test, one-sided (less), level 0.01, standard deviation 2";

        // A whole number in third place is the largest size for both kinds of effect.
        var fixedEffect = test.FindSize(0.8, -1, 500);
        Assert.Equal((Description, 0.8, 500), (fixedEffect.Test, fixedEffect.Target, fixedEffect.LargestSize));
        Assert.Equal((-1.0, null, null), (fixedEffect.Effect, fixedEffect.Effects, fixedEffect.Relevant));

        var uncertain = test.FindSize(0.7, losses, 600, relevant: -0.25);
        Assert.Equal((Description, 0.7, 600), (uncertain.Test, uncertain.Target, uncertain.LargestSize));
        Assert.Equal((null, losses, -0.25), (uncertain.Effect, uncertain.Effects, uncertain.Relevant));
        Assert.Equal(losses.CumulativeProbability(-0.25), uncertain.Ceiling);

        // A target equal to the ceiling is out of reach. The probability is then the one at the largest size.
        var ambitious = test.FindSize(uncertain.Ceiling, losses, 600, relevant: -0.25);
        Assert.Equal(PlannedSizeStatus.OutOfReach, ambitious.Status);
        Assert.Equal(test.GetProbabilityOfSuccess(600, losses, -0.25), ambitious.Probability);

        Assert.Equal(PlannedSizeStatus.NotStarted, default(PlannedSize).Status);
    }

    [Theory]
    [InlineData(0.3)]
    [InlineData(0.37)]
    public void ProbabilityOfSuccess_KeepsItsDigits_WhereAnEffectThatCountsIsVeryUnlikely(double relevant)
    {
        // These effects are 30 standard deviations or more from the mean. Nearly all of those that count are within a
        // thousandth of the smallest one, so their average power is close to its power.
        var test = PlannedTTest.TwoSample(1, AlternativeHypothesis.Greater, 0.025);
        var effects = new NormalDistribution(0, 0.01);
        var ceiling = effects.UpperProbability(relevant);
        var success = test.GetProbabilityOfSuccess(64, effects, relevant);

        Assert.True(ceiling is > 0 and < 1e-190);
        Assert.InRange(success / ceiling, test.GetPower(64, relevant), test.GetPower(64, relevant + 0.001));
    }

    [Fact]
    public void FindEffect_GivesTheEffectWithTheTargetPower()
    {
        foreach (var alternative in Enum.GetValues<AlternativeHypothesis>())
        {
            foreach (var (size, level, target) in new[] { (40, 0.05, 0.8), (2, 0.05, 0.9), (2, 1e-12, 0.99), (1_000_000, 0.001, 0.0011) })
            {
                var test = PlannedTTest.TwoSample(10, alternative, level);
                var effect = test.FindEffect(size, target);

                Assert.Equal(alternative == AlternativeHypothesis.Less, effect < 0);
                Assert.Equal(target, test.GetPower(size, effect), 1e-10);
            }
        }

        Assert.Equal(6.342985291375, PlannedTTest.TwoSample(10).FindEffect(40, 0.8), 1e-9);
    }

    [Theory]
    [InlineData(63, 0.469559474747278)]
    [InlineData(64, 0.519721752360557)]
    [InlineData(71, 0.828470372880174)]
    public void ProbabilityOfWidth_MatchesTheReference(int size, double expected)
    {
        Assert.Equal(expected, PlannedTTest.TwoSample(10).GetProbabilityOfWidth(size, 7), 1e-12);
    }

    [Fact]
    public void ProbabilityOfWidth_KeepsItsDigits_ForAVeryNarrowInterval()
    {
        // With two values the chance is proportional to the width. The value is an error function with 20 digits from mpmath.
        const double Expected = 4.4402683197879090e-202;

        Assert.Equal(Expected, PlannedTTest.OneSample(1).GetProbabilityOfWidth(2, 1e-200), 1e-14 * Expected);
    }

    [Theory]
    [InlineData(AlternativeHypothesis.TwoSided)]
    [InlineData(AlternativeHypothesis.Greater)]
    [InlineData(AlternativeHypothesis.Less)]
    public void Plans_MatchSimulationsOfTheTestsThemselves(AlternativeHypothesis alternative)
    {
        const int Replicates = 20_000;
        const int Size = 6;
        const double Effect = 0.8;
        const double Width = 2.2;
        var random = new Pcg64Dxsm(11);
        var treated = new NormalDistribution(Effect, 1);
        var control = NormalDistribution.Standard;

        (string Name, PlannedTTest Plan, Func<TTestResult> Run)[] cases =
        [
            ("one sample", PlannedTTest.OneSample(1, alternative), () =>
                TTest.OneSample<double>(treated.Sample(Size, random), 0, alternative)),
            ("pairs", PlannedTTest.Paired(1, alternative), () =>
                TTest.Paired<double, double>(treated.Sample(Size, random), new double[Size], alternative: alternative)),
            ("two samples", PlannedTTest.TwoSample(1, alternative), () =>
                TTest.TwoSample<double, double>(
                    treated.Sample(Size, random),
                    control.Sample(Size, random),
                    alternative: alternative,
                    equalVariances: true)),
        ];

        foreach (var (name, plan, run) in cases)
        {
            var expected = plan.GetResult(Size, Effect);
            var (found, wrong, narrow) = (0, 0, 0);
            var (total, squares) = (0.0, 0.0);

            for (var i = 0; i < Replicates; i++)
            {
                var result = run();
                if (alternative == AlternativeHypothesis.TwoSided)
                {
                    var (lower, upper) = result.GetConfidenceInterval();
                    narrow += upper - lower <= Width ? 1 : 0;
                }

                if (result.PValue <= 0.05)
                {
                    var estimate = result.Estimate;
                    found++;
                    wrong += estimate < 0 ? 1 : 0;
                    total += Math.Abs(estimate);
                    squares += estimate * estimate;
                }
            }

            AssertRate(expected.Power, found, Replicates, $"{name}, power");
            if (alternative != AlternativeHypothesis.Less)
            {
                AssertRate(expected.WrongSignRate, wrong, found, $"{name}, wrong sign");
                var mean = total / found;
                var error = Math.Sqrt(((squares / found) - (mean * mean)) / found);
                Assert.True(
                    Math.Abs(mean - (Effect * expected.Exaggeration)) <= 4 * error,
                    $"{name}: the mean significant estimate is {mean:F4} and the plan says {Effect * expected.Exaggeration:F4}.");
            }

            if (alternative == AlternativeHypothesis.TwoSided)
            {
                AssertRate(plan.GetProbabilityOfWidth(Size, Width), narrow, Replicates, $"{name}, width");
            }
        }

        static void AssertRate(double expected, int count, int total, string what)
        {
            var rate = (double)count / total;
            var error = Math.Sqrt(expected * (1 - expected) / total);
            Assert.True(
                Math.Abs(rate - expected) <= (4 * error) + (1.0 / total), $"{what}: simulated {rate:F4}, planned {expected:F4}.");
        }
    }

    [Fact]
    public void InvalidPlans_AreRefused()
    {
        foreach (var value in new[] { 0, -1, double.NaN, double.PositiveInfinity })
        {
            AssertOutOfRange("standardDeviation", () => PlannedTTest.OneSample(value));
            AssertOutOfRange("standardError", () => PlannedTTest.FromStandardError(1, value));
            AssertOutOfRange("width", () => PlannedTTest.TwoSample(1).GetProbabilityOfWidth(9, value));
        }

        foreach (var value in new[] { 0, 9e-13, 0.5, 1, -0.1, double.NaN })
        {
            AssertOutOfRange("level", () => PlannedTTest.Paired(1, level: value));
            AssertOutOfRange("level", () => PlannedTTest.FromStandardError(1, 1, level: value));
        }

        AssertOutOfRange("alternative", () => PlannedTTest.TwoSample(1, (AlternativeHypothesis)9));
        AssertOutOfRange("degreesOfFreedom", () => PlannedTTest.FromStandardError(1, 1, 0.9));
        AssertOutOfRange("degreesOfFreedom", () => PlannedTTest.FromStandardError(1, 1, double.NaN));
        AssertOutOfRange("effect", () => PlannedTTest.FromStandardError(double.NaN, 1));
    }

    [Fact]
    public void InvalidQuestions_AreRefused()
    {
        var test = PlannedTTest.TwoSample(1);
        var upward = PlannedTTest.TwoSample(1, AlternativeHypothesis.Greater);
        var downward = PlannedTTest.TwoSample(1, AlternativeHypothesis.Less);

        AssertOutOfRange("size", () => test.GetPower(1, 1));
        AssertOutOfRange("size", () => test.GetResult(1, 1));
        AssertOutOfRange("size", () => test.FindEffect(1, 0.8));
        AssertOutOfRange("size", () => test.GetProbabilityOfWidth(1, 1));
        AssertOutOfRange("size", () => upward.GetProbabilityOfSuccess(1, s_effects));
        AssertOutOfRange("largestSize", () => test.FindSize(0.8, 1, 1));
        AssertOutOfRange("effect", () => test.GetPower(9, double.NegativeInfinity));

        foreach (var target in new[] { 0.05, 1, double.NaN, -1 })
        {
            AssertOutOfRange("target", () => test.FindSize(target, 1));
            AssertOutOfRange("target", () => test.FindEffect(9, target));
        }

        AssertOutOfRange("target", () => upward.FindSize(0, s_effects));
        AssertOutOfRange("relevant", () => upward.GetProbabilityOfSuccess(9, s_effects, -0.1));
        AssertOutOfRange("relevant", () => downward.GetProbabilityOfSuccess(9, s_effects, 0.1));
        AssertOutOfRange("relevant", () => upward.FindSize(0.5, s_effects, relevant: double.NaN));
        Assert.Throws<ArgumentNullException>("effects", () => upward.GetProbabilityOfSuccess(9, null!));
        Assert.Throws<InvalidOperationException>(() => test.GetProbabilityOfSuccess(9, s_effects));
        Assert.Throws<InvalidOperationException>(() => test.FindSize(0.5, s_effects));
        Assert.Throws<InvalidOperationException>(() => upward.GetProbabilityOfWidth(9, 1));
    }

    private static void AssertOutOfRange(string name, Func<object> action)
    {
        Assert.Throws<ArgumentOutOfRangeException>(name, action);
    }
}
