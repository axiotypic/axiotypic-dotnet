// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>
/// Checks planned tests of two proportions against sums over every pair of counts, with <see cref="TwoWayTable"/> or
/// statsmodels as the judge of which pairs are significant.
/// </summary>
public class PlannedProportionTestTests
{
    private static readonly PlannedProportionTest s_pooled = PlannedProportionTest.TwoSample(pooled: true);
    private static readonly PlannedProportionTest s_unpooled = PlannedProportionTest.TwoSample(pooled: false);

    [Theory]
    [InlineData(80, 0.2, 0.4, true, 0.05, 0.8009468753383695, 1.270792599907304e-6, 1.123292228489723)]
    [InlineData(80, 0.2, 0.4, false, 0.05, 0.8018190372404857, 1.278071408124694e-6, 1.12288585124265)]
    [InlineData(40, 0.02, 0.2, true, 0.01, 0.4930128043394005, 3.822356331703488e-9, 1.293084989271253)]
    [InlineData(40, 0.02, 0.2, false, 0.01, 0.6208408701738322, 3.175568413046504e-8, 1.218081800708967)]
    [InlineData(20, 0.41, 0.5, true, 0.05, 0.07840176231828, 0.06240377404176146, 4.247238276149683)]
    [InlineData(20, 0.5, 0.41, false, 0.05, 0.1286742063852592, 0.07762962451416456, 3.889274360138519)]
    [InlineData(25, 0.0, 0.3, true, 0.05, 0.9667594834091571, 0.0, 1.022101040054917)]
    [InlineData(25, 1.0, 0.8, false, 0.05, 0.7660067407738089, 0.0, 1.155972350707918)]
    [InlineData(60, 0.3, 0.35, true, 1e-6, 4.380638355506381e-6, 0.002619203740199419, 8.736074199025449)]
    public void Result_MatchesTheReference(
        int size, double first, double second, bool pooled, double level, double power, double wrongSign, double exaggeration)
    {
        // The values are sums over every pair of counts with 40 digits from mpmath 1.4.1. For the pooled test, statsmodels 0.15.0
        // gives the statistic that decides which pairs are significant.
        var test = PlannedProportionTest.TwoSample(pooled, level);
        var result = test.GetResult(size, first, second);

        Assert.Equal(power, result.Power, 1e-13 * power);
        Assert.Equal(wrongSign, result.WrongSignRate, 1e-12 * wrongSign);
        Assert.Equal(exaggeration, result.Exaggeration, 1e-12 * exaggeration);
        Assert.Equal(result.Power, test.GetPower(size, first, second));
    }

    [Theory]
    [InlineData(20_000, 0.3, 0.31, 0.5840049826280507)]
    [InlineData(1_000_000, 0.5, 0.502, 0.807587619611571)]
    public void Power_MatchesTheReference_InALargeStudy(int size, double first, double second, double expected)
    {
        // The values are sums of SciPy 1.18.1 probabilities over the pairs within 9.5 standard deviations.
        Assert.Equal(expected, s_pooled.GetPower(size, first, second), 1e-11);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Power_AtTheLargestSize_CanIncludeEverySuccess(bool pooled)
    {
        // Counting failures instead of successes reverses the difference but leaves a two-sided test unchanged.
        var test = PlannedProportionTest.TwoSample(pooled);
        var failure = Math.ScaleB(1.0, -27);
        var expected = test.GetPower(int.MaxValue, failure, 0.0);

        Assert.InRange(expected, 0.99, Math.BitDecrement(1.0));
        Assert.Equal(expected, test.GetResult(int.MaxValue, 1.0 - failure, 1.0).Power, 1e-13);
        Assert.Equal(0.0, test.GetPower(int.MaxValue, 1.0, 1.0));
    }

    [Theory]
    [InlineData(2, 0.125)]
    [InlineData(13, 0.07556131482124329)]
    public void Power_WithEqualProportions_IsTheRateOfFalsePositives(int size, double expected)
    {
        // With two people in each group only (0, 2) and (2, 0) are significant. They are 2 of 16 equally likely outcomes.
        var result = s_pooled.GetResult(size, 0.5, 0.5);

        Assert.Equal(expected, result.Power, 1e-14);
        Assert.Equal((double.NaN, double.NaN), (result.WrongSignRate, result.Exaggeration));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Result_CountsThePairsThatTheTestFindsSignificant(bool pooled)
    {
        // This runs the library's own test on every pair of counts, so it covers every decision and not a sample of them.
        double[] proportions = [0.0, 0.03, 0.4, 0.5, 0.85, 1.0];
        foreach (var level in new[] { 0.001, 0.05, 0.3 })
        {
            var test = PlannedProportionTest.TwoSample(pooled, level);
            foreach (var size in new[] { 1, 2, 3, 7, 16, 25 })
            {
                var outcomes = new List<(int First, int Second, double Difference)>();
                for (var i = 0; i <= size; i++)
                {
                    for (var j = 0; j <= size; j++)
                    {
                        var table = TwoWayTable.Analyze([i, size - i, j, size - j], 2, 2);
                        var comparison = table.CompareProportions(pooled);
                        if (comparison.PValue <= level)
                        {
                            outcomes.Add((i, j, comparison.Difference));
                        }
                    }
                }

                foreach (var first in proportions)
                {
                    foreach (var second in proportions)
                    {
                        var (firstCount, secondCount) =
                            (new BinomialDistribution(size, first), new BinomialDistribution(size, second));
                        double Sum(Func<double, double> weigh) => outcomes.Sum(o =>
                            firstCount.Probability(o.First) * secondCount.Probability(o.Second) * weigh(o.Difference));

                        var power = Sum(_ => 1.0);
                        var result = test.GetResult(size, first, second);
                        Assert.Equal(power, result.Power, 1e-13);
                        if (first != second && power > 0.0)
                        {
                            var difference = first - second;
                            Assert.Equal(Sum(d => d * difference < 0.0 ? 1.0 : 0.0), result.WrongSignRate * power, 1e-13);
                            Assert.Equal(Sum(Math.Abs), result.Exaggeration * power * Math.Abs(difference), 1e-13);
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void PooledTest_IsPearsonsTestWithoutACorrection()
    {
        // The documentation says so, which lets a caller plan a chi-squared test.
        var table = TwoWayTable.Analyze([9, 21, 17, 13], 2, 2);

        Assert.Equal(table.Independence(continuityCorrection: false).PValue, table.CompareProportions(pooled: true).PValue, 1e-14);
    }

    [Fact]
    public void Power_IsTheSame_WithTheGroupsOrTheOutcomesExchanged()
    {
        foreach (var test in new[] { s_pooled, s_unpooled })
        {
            foreach (var (first, second) in new[] { (0.125, 0.375), (0.0, 0.25), (0.5, 0.8125) })
            {
                var power = test.GetPower(37, first, second);

                Assert.Equal(power, test.GetPower(37, second, first), 1e-14);
                Assert.Equal(power, test.GetPower(37, 1.0 - first, 1.0 - second), 1e-14);
            }
        }
    }

    [Theory]
    [InlineData(85, null, 0.7999090367299236)]
    [InlineData(88, null, 0.8126846064135019)]
    [InlineData(90, null, 0.7974552793946027)]
    [InlineData(91, 91, 0.8037135031838345)]
    [InlineData(500, 91, 0.8037135031838345)]
    [InlineData(1_000_000, 91, 0.8037135031838345)]
    public void FindSize_GivesASizeThatHolds(int largestSize, int? size, double probability)
    {
        // Groups of 86, 87 and 88 reach the target, but groups of 89 and 90 do not. A search up to 88 must not give 86.
        Assert.True(s_pooled.GetPower(86, 0.41, 0.62) > 0.8);
        Assert.True(s_pooled.GetPower(89, 0.41, 0.62) < 0.8);

        var result = s_pooled.FindSize(0.8, 0.41, 0.62, largestSize);

        Assert.Equal(size, result.Size);
        Assert.Equal(size is null ? PlannedSizeStatus.LargestSizeTooSmall : PlannedSizeStatus.Found, result.Status);
        Assert.Equal(probability, result.Probability, 1e-13);
        Assert.Equal(1.0, result.Ceiling);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FindSize_MatchesAScanOfEverySize(bool pooled)
    {
        // The scan starts far above the answer, where every study reaches the target.
        double[] proportions = [0.0, 0.02, 0.1, 0.3, 0.55, 0.9, 1.0];
        foreach (var (level, target) in new[] { (0.05, 0.8), (0.01, 0.95), (0.2, 0.3), (0.05, 0.1) })
        {
            var test = PlannedProportionTest.TwoSample(pooled, level);
            foreach (var first in proportions)
            {
                foreach (var second in proportions)
                {
                    var result = test.FindSize(target, first, second);
                    if (first == second || Math.Abs(first - second) < 0.15 || result.Status == PlannedSizeStatus.OutOfReach)
                    {
                        continue;
                    }

                    var size = (3 * result.Size!.Value) + 100;
                    while (size > 0 && test.GetPower(size, first, second) >= target)
                    {
                        size--;
                    }

                    Assert.Equal(size + 1, result.Size);
                    Assert.Equal(test.GetPower(size + 1, first, second), result.Probability);
                }
            }
        }
    }

    [Theory]
    [InlineData(0.8, 0.5, 0.51, 39_237)]
    [InlineData(0.07, 0.5, 0.503, 9_937)]
    [InlineData(0.999, 0.5, 0.5066, 292_663)]
    public void FindSize_FindsALargeStudy(double target, double first, double second, int expected)
    {
        // For the last two cases, scans of every size from much larger ones give the same sizes. They started from about
        // 213,000 and 370,000.
        var result = s_pooled.FindSize(target, first, second);

        Assert.Equal(expected, result.Size);
        Assert.True(s_pooled.GetPower(expected - 1, first, second) < target);
    }

    [Theory]
    [InlineData(true, 0.3, 0.3, 0.05)]
    [InlineData(false, 0.3, 0.3, 0.05)]
    [InlineData(true, 0.0, 0.0, 0.0)]
    [InlineData(true, 1.0, 1.0, 0.0)]
    [InlineData(false, 0.0, 1.0, 0.0)]
    [InlineData(false, 1.0, 0.0, 0.0)]
    public void FindSize_SaysWhenTheTargetIsOutOfReach(bool pooled, double first, double second, double ceiling)
    {
        var test = PlannedProportionTest.TwoSample(pooled);
        var result = test.FindSize(0.8, first, second, 200);

        Assert.Equal((PlannedSizeStatus.OutOfReach, null, ceiling), (result.Status, result.Size, result.Ceiling));
        Assert.Equal(test.GetPower(200, first, second), result.Probability);
        if (ceiling == 0.0)
        {
            // The test has no standard error in any such study, or finds no difference.
            var risks = test.GetResult(200, first, second);
            Assert.Equal((0.0, double.NaN, double.NaN), (risks.Power, risks.WrongSignRate, risks.Exaggeration));
        }
    }

    [Fact]
    public void FindSize_EndsSoon_WhereOnlyAnEnormousStudyWouldHold()
    {
        // With two people in each group the rate of false positives is 12.5%, above the target. A difference this small needs
        // about 1e32 people, which is more than an integer can hold.
        var tiny = s_pooled.FindSize(0.1, 0.5, Math.BitIncrement(0.5), 2);
        Assert.Equal((PlannedSizeStatus.LargestSizeTooSmall, null), (tiny.Status, tiny.Size));
        Assert.Equal(0.125, tiny.Probability, 1e-14);

        // Here the answer is some millions, so a scan down from there would take many minutes.
        var small = s_pooled.FindSize(0.07, 0.5, 0.5002, 13);
        Assert.Equal((PlannedSizeStatus.LargestSizeTooSmall, null), (small.Status, small.Size));
        Assert.True(small.Probability > 0.07);
        Assert.True(s_pooled.GetPower(1_000_000, 0.5, 0.5002) < 0.07);
    }

    [Theory]
    [InlineData(int.MaxValue - 1)]
    [InlineData(int.MaxValue)]
    public void FindSize_DoesNotClaimWhatItCannotShow_AboutTheLargestStudies(int largestSize)
    {
        // The bound settles no size here. In the first plan the largest study that an integer can count misses the target,
        // although one with a person less in each group reaches it.
        const double First = 0.02830494988165095;
        var missed = s_pooled.FindSize(0.8, First, 0.028319130734886667, largestSize, mostSteps: 10_000_000);
        Assert.Equal((PlannedSizeStatus.LargestSizeTooSmall, null), (missed.Status, missed.Size));

        // In the second one, both studies reach the target, but nothing shows that larger ones would.
        var unknown = s_pooled.FindSize(0.8, First, 0.0283191308, largestSize, mostSteps: 10_000_000);
        Assert.Equal((PlannedSizeStatus.Undecided, null), (unknown.Status, unknown.Size));
        Assert.True(unknown.Probability > 0.8);
    }

    [Theory]
    [InlineData(500)]
    [InlineData(90)]
    public void FindSize_IsUndecided_WhenItRunsOutOfWork(int largestSize)
    {
        // The first search runs out on its way down from a settled size. The second does so while it checks the sizes above
        // the largest one, because its target is lower and 91 is not the answer.
        var target = largestSize == 500 ? 0.8 : 0.79;
        var result = s_pooled.FindSize(target, 0.41, 0.62, largestSize, mostSteps: 1_000);

        Assert.Equal((PlannedSizeStatus.Undecided, null), (result.Status, result.Size));
        Assert.Equal(s_pooled.GetPower(largestSize, 0.41, 0.62), result.Probability);
    }

    [Fact]
    public void FindSize_ReachesTheTarget_WhereMostStudiesHaveNoResult()
    {
        // Nearly every study has estimates of exactly 0 and 1 here, so the bound is as close as rounding allows.
        var result = s_unpooled.FindSize(0.8, 2e-9, 1.0, int.MaxValue);

        // The power is 1 - (1 - 2e-9)^n, and ln(0.2) / ln(1 - 2e-9) is 804,718,955.4.
        Assert.Equal((PlannedSizeStatus.Found, 804_718_956), (result.Status, result.Size));
        Assert.True(result.Probability >= 0.8);
    }

    [Fact]
    public void FindSize_AcceptsATargetVeryCloseToOne()
    {
        // The sum of the significant results falls short of one by more than the target allows in a large study. The chance
        // of a miss with 66 people is 6.5014e-16 from mpmath, and with 65 it is 1.2421e-15.
        const double Target = 0.999999999999999;
        foreach (var largestSize in new[] { 66, 1_000, 1_000_000 })
        {
            var result = s_pooled.FindSize(Target, 0.0, 0.5, largestSize);
            Assert.Equal(66, result.Size);
            Assert.True(result.Probability >= Target);
        }

        Assert.Equal(1.0, s_pooled.GetPower(1_000_000, 0.0, 0.5));
        Assert.Equal(9.3183354470172646e-14, 1.0 - s_pooled.GetPower(40, 0.02, 0.8), 2e-16);
    }

    [Theory]
    [InlineData(1e-19, 1.0, 1e-18, 0.9)]
    [InlineData(1e-12, 1.0, 9.99999999995e-12, 0.90000000000045)]
    [InlineData(1.0, 1e-3, 0.0099551197902517903, 0.90044962421282845)]
    public void Result_KeepsItsDigits_WhereMostStudiesHaveNoResult(
        double first, double second, double power, double exaggeration)
    {
        // The values are sums over every pair of counts with 60 digits from mpmath 1.4.1.
        var result = s_unpooled.GetResult(10, first, second);

        Assert.Equal(power, result.Power, 1e-11 * power);
        Assert.Equal(0.0, result.WrongSignRate);
        Assert.Equal(exaggeration, result.Exaggeration, 1e-13);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Level_EqualToAPValue_CountsAsSignificant(bool pooled)
    {
        // A small change of the level adds or removes only the tables with exactly this p-value. A tolerance would also accept
        // them at the level just below it.
        foreach (var (size, first, second) in new[] { (2, 0, 2), (7, 2, 6), (12, 3, 9), (30, 11, 19), (200, 90, 111) })
        {
            var pValue = TwoWayTable.Analyze([first, size - first, second, size - second], 2, 2)
                .CompareProportions(pooled).PValue;
            if (double.IsNaN(pValue))
            {
                continue;
            }

            foreach (var level in new[] { Math.BitDecrement(pValue), pValue, Math.BitIncrement(pValue) })
            {
                var (firstCounts, secondCounts) = (new BinomialDistribution(size, 0.4), new BinomialDistribution(size, 0.6));
                var expected = 0.0;
                for (var i = 0; i <= size; i++)
                {
                    for (var j = 0; j <= size; j++)
                    {
                        var other = ProportionDifference.Compare(i, size - i, j, size - j, pooled).PValue;
                        expected += other <= level ? firstCounts.Probability(i) * secondCounts.Probability(j) : 0.0;
                    }
                }

                var power = PlannedProportionTest.TwoSample(pooled, level).GetPower(size, 0.4, 0.6);
                Assert.Equal(expected, power, 1e-13);
            }
        }
    }

    [Fact]
    public void Level_EqualToThePValueOfTheOnlyTable_FindsTheSize()
    {
        var level = TwoWayTable.Analyze([0, 2, 2, 0], 2, 2).CompareProportions(pooled: true).PValue;

        Assert.Equal(2, PlannedProportionTest.TwoSample(true, level).FindSize(0.8, 0.0, 1.0).Size);
        Assert.Equal(3, PlannedProportionTest.TwoSample(true, Math.BitDecrement(level)).FindSize(0.8, 0.0, 1.0).Size);
    }

    [Fact]
    public void Results_HoldEverythingTheyWereCalculatedFrom()
    {
        var test = PlannedProportionTest.TwoSample(pooled: false, level: 0.01);
        const string Description = "Two-sample z-test of proportions, unpooled, two-sided, level 0.01";
        Assert.Equal((false, 0.01, Description), (test.IsPooled, test.Level, test.ToString()));

        var result = test.GetResult(30, 0.2, 0.5);
        Assert.Equal((Description, 30, (0.2, 0.5)), (result.Test, result.Size, result.Proportions));
        Assert.Equal((false, 0.01), (result.IsPooled, result.Level));

        var size = test.FindSize(0.7, 0.2, 0.5, 400);
        Assert.Equal((Description, 0.7, (0.2, 0.5), 400), (size.Test, size.Target, size.Proportions, size.LargestSize));
        Assert.Equal((null, null, null), (size.Effect, size.Effects, size.Relevant));
        Assert.Contains($"Proportions = {(0.2, 0.5)}", size.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0.9e-12)]
    [InlineData(0.5)]
    [InlineData(double.NaN)]
    public void Level_OutOfRange_IsRefused(double level)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(() => PlannedProportionTest.TwoSample(true, level));
        Assert.Equal("level", error.ParamName);
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.1)]
    [InlineData(double.NaN)]
    public void Proportions_OutOfRange_AreRefused(double value)
    {
        Assert.Equal("first", Assert.Throws<ArgumentOutOfRangeException>(() => s_pooled.GetPower(9, value, 0.5)).ParamName);
        Assert.Equal("second", Assert.Throws<ArgumentOutOfRangeException>(() => s_pooled.GetResult(9, 0.5, value)).ParamName);
        Assert.Equal("second", Assert.Throws<ArgumentOutOfRangeException>(() => s_pooled.FindSize(0.8, 0.5, value)).ParamName);
    }

    [Fact]
    public void SizesAndTargets_OutOfRange_AreRefused()
    {
        Assert.Equal("size", Assert.Throws<ArgumentOutOfRangeException>(() => s_pooled.GetPower(0, 0.1, 0.5)).ParamName);
        Assert.Equal("size", Assert.Throws<ArgumentOutOfRangeException>(() => s_pooled.GetResult(-1, 0.1, 0.5)).ParamName);
        Assert.Equal(
            "largestSize", Assert.Throws<ArgumentOutOfRangeException>(() => s_pooled.FindSize(0.8, 0.1, 0.5, 0)).ParamName);
        foreach (var target in new[] { 0.05, 1.0, double.NaN })
        {
            Assert.Equal(
                "target", Assert.Throws<ArgumentOutOfRangeException>(() => s_pooled.FindSize(target, 0.1, 0.5)).ParamName);
        }
    }
}
