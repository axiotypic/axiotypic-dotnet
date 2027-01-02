// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public sealed class TukeyTestTests
{
    // The distribution is within 7e-14 of its references. A rounding error in the statistic changes a small p-value by up
    // to about 100 times as much.
    private const double ProbabilityTolerance = 1e-12;
    private const double Tolerance = 1e-13;

    private static readonly JsonElement s_reference = ReferenceFile.Load("tukey.json").GetProperty("cases");

    public static TheoryData<string> References => ReferenceFile.Names(s_reference);

    [Theory]
    [MemberData(nameof(References))]
    public void EveryReferenceMatches(string name)
    {
        var entry = ReferenceFile.Find(s_reference, name);
        var groups = entry.GetProperty("groups").EnumerateArray().Select(ReferenceFile.Doubles).ToArray();
        var level = entry.GetProperty("level").GetDouble();
        var test = TukeyTest.PairwiseMeans(groups, level);

        Assert.Equal(level, test.Level);
        Assert.Equal(entry.GetProperty("degreesOfFreedom").GetInt32(), test.DegreesOfFreedom);
        AssertClose(entry.GetProperty("pooledVariance").GetDouble(), test.PooledVariance, Tolerance);

        var expected = entry.GetProperty("comparisons").EnumerateArray().ToArray();
        Assert.Equal(groups.Length * (groups.Length - 1) / 2, expected.Length);
        Assert.Equal(expected.Length, test.Comparisons.Count);
        foreach (var (reference, pair) in expected.Zip(test.Comparisons))
        {
            Assert.Equal(reference.GetProperty("first").GetInt32(), pair.First);
            Assert.Equal(reference.GetProperty("second").GetInt32(), pair.Second);
            AssertClose(reference.GetProperty("difference").GetDouble(), pair.Difference, Tolerance);
            AssertClose(reference.GetProperty("standardError").GetDouble(), pair.StandardError, Tolerance);
            // SciPy asks its integrals for an absolute error of 1e-11. Below 1e-3 the reference comes from mpmath instead.
            var probability = reference.GetProperty("pValue").GetDouble();
            Assert.Equal(probability, pair.PValue, probability > 1e-3 ? 5e-11 : ProbabilityTolerance * probability);

            // An end can be close to zero, so compare it with the width.
            var (lower, upper) = (reference.GetProperty("lower").GetDouble(), reference.GetProperty("upper").GetDouble());
            var limit = 1e-9 * (upper - lower);
            Assert.Equal(lower, pair.ConfidenceInterval.Lower, limit);
            Assert.Equal(upper, pair.ConfidenceInterval.Upper, limit);
        }
    }

    [Fact]
    public void ThePublishedExampleMatches()
    {
        // The NIST/SEMATECH e-Handbook of Statistical Methods gives the data in section 7.4.3.6 and these 95% intervals in
        // section 7.4.7.1, retrieved on 31 December 2026:
        // https://www.itl.nist.gov/div898/handbook/prc/section4/prc436.htm
        // https://www.itl.nist.gov/div898/handbook/prc/section4/prc471.htm
        double[][] groups =
        [
            [6.9, 5.4, 5.8, 4.6, 4.0], [8.3, 6.8, 7.8, 9.2, 6.5], [8.0, 10.5, 8.1, 6.9, 9.3], [5.8, 3.8, 6.1, 5.6, 6.2],
        ];
        var test = TukeyTest.PairwiseMeans(groups);
        Assert.Equal(16, test.DegreesOfFreedom);
        Assert.Equal(1.331, test.PooledVariance, 5e-4);

        // The page works from rounded numbers, so its last digit can be one off.
        AssertInterval(-4.47, -0.29, 0, 1);
        AssertInterval(-5.31, -1.13, 0, 2);
        AssertInterval(-2.25, 1.93, 0, 3);
        AssertInterval(-2.93, 1.25, 1, 2);
        AssertInterval(0.13, 4.31, 1, 3);
        AssertInterval(0.97, 5.15, 2, 3);

        void AssertInterval(double lower, double upper, int first, int second)
        {
            var pair = test.Comparisons.Single(p => p.First == first && p.Second == second);
            Assert.Equal(lower, pair.ConfidenceInterval.Lower, 0.015);
            Assert.Equal(upper, pair.ConfidenceInterval.Upper, 0.015);
        }
    }

    [Fact]
    public void TwoGroupsMatchATTest()
    {
        double[] x = [1, 2, 3];
        double[] y = [3, 4, 5];
        var simple = Assert.Single(TukeyTest.PairwiseMeans([x, y]).Comparisons);
        Assert.Equal(-2.0, simple.Difference);
        Assert.Equal(0.070484, simple.PValue, 5e-7);

        double[] longer = [2.5, 9.1, 4.4, 7.3, 5.2, 6.6, 8.8];
        foreach (var other in new[] { x, y })
        {
            foreach (var level in new[] { 1e-12, 0.3, 0.95, 0.9999 })
            {
                var expected = TTest.TwoSample(longer, other, equalVariances: true);
                var pair = Assert.Single(TukeyTest.PairwiseMeans([longer, other], level).Comparisons);
                AssertClose(expected.Estimate, pair.Difference, Tolerance);
                AssertClose(expected.StandardError, pair.StandardError, Tolerance);
                AssertClose(expected.PValue, pair.PValue, ProbabilityTolerance);
                var (lower, upper) = expected.GetConfidenceInterval(level);
                AssertClose(lower, pair.ConfidenceInterval.Lower, ProbabilityTolerance);
                AssertClose(upper, pair.ConfidenceInterval.Upper, ProbabilityTolerance);
            }
        }
    }

    [Theory]
    [InlineData(1e-15)]
    [InlineData(1e-6)]
    [InlineData(0.4)]
    public void ALowLevelKeepsItsDigits(double level)
    {
        // The means are equal, so each end is the width alone.
        double[] x = [1, 3];
        double[] y = [0, 2, 4];
        var (lower, upper) = TTest.TwoSample(x, y, equalVariances: true).GetConfidenceInterval(level);
        var interval = TukeyTest.PairwiseMeans([x, y], level).Comparisons[0].ConfidenceInterval;
        AssertClose(lower, interval.Lower, ProbabilityTolerance);
        AssertClose(upper, interval.Upper, ProbabilityTolerance);
    }

    [Fact]
    public void ALowLevelOfThreeGroupsKeepsItsDigits()
    {
        // The probability of a studentized range below a small q is √3 q² / (2π) for three groups. The standard error is
        // √3 × 1e300, so half the width at a level L is √(π √3 L) × 1e300.
        var pair = TukeyTest.PairwiseMeans<double>([[-1e300, 1e300], [0], [0]], 1e-300).Comparisons[0];
        var half = Math.Sqrt(Math.PI * Math.Sqrt(3.0)) * 1e150;
        AssertClose(-half, pair.ConfidenceInterval.Lower, ProbabilityTolerance);
        AssertClose(half, pair.ConfidenceInterval.Upper, ProbabilityTolerance);
    }

    [Fact]
    public void AnIntervalAllowsForADifferenceAndAWidthOfVeryDifferentSizes()
    {
        // The width is too small to move the ends.
        var pair = Assert.Single(TukeyTest.PairwiseMeans<double>([[-1e-5, 1e-5], [1.5e308]]).Comparisons);
        Assert.Equal((-1.5e308, -1.5e308), pair.ConfidenceInterval);

        // The difference is too small to move them. The standard error is √3 × 1e300, and with one degree of freedom the
        // 0.975 quantile of t is tan(0.475 π).
        pair = Assert.Single(TukeyTest.PairwiseMeans<double>([[-1e300, 1e300], [1e-10]]).Comparisons);
        var half = Math.Tan(0.475 * Math.PI) * Math.Sqrt(3.0) * 1e300;
        AssertClose(-half, pair.ConfidenceInterval.Lower, ProbabilityTolerance);
        AssertClose(half, pair.ConfidenceInterval.Upper, ProbabilityTolerance);
    }

    [Fact]
    public void AMeanThatRoundsDoesNotLookLikeADifference()
    {
        // The rounded sum of some of these groups divided by their size is not the value itself.
        for (var tenths = 1; tenths < 60; tenths++)
        {
            for (var size = 2; size < 12; size++)
            {
                var value = tenths / 10.0;
                double[][] groups = [[.. Enumerable.Repeat(value, size)], [value]];
                var pair = Assert.Single(TukeyTest.PairwiseMeans(groups).Comparisons);
                Assert.True(pair.Difference == 0.0 && double.IsNaN(pair.PValue), $"{size} times {value}: {pair}");
            }
        }
    }

    [Fact]
    public void SwappingAPairNegatesItsDifference()
    {
        double[][] groups = [[4, 9, 1, 4], [7, 2, 8, 9, 9, 3, 5], [16, 14, 10, 12, 15]];
        var forward = TukeyTest.PairwiseMeans(groups).Comparisons;
        var backward = TukeyTest.PairwiseMeans([groups[2], groups[1], groups[0]]).Comparisons;

        foreach (var pair in forward)
        {
            var swapped = backward.Single(p => p.First == 2 - pair.Second && p.Second == 2 - pair.First);
            Assert.Equal(-pair.Difference, swapped.Difference, 1e-14);
            AssertClose(pair.StandardError, swapped.StandardError, Tolerance);
            AssertClose(pair.PValue, swapped.PValue, ProbabilityTolerance);
            Assert.Equal(-pair.ConfidenceInterval.Upper, swapped.ConfidenceInterval.Lower, 1e-12);
            Assert.Equal(-pair.ConfidenceInterval.Lower, swapped.ConfidenceInterval.Upper, 1e-12);
        }

        Assert.Equal([4, 9, 1, 4], groups[0]);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void AnIntervalLeavesOutZeroIfThePValueIsBelowTheRest()
    {
        double[][] groups = [[4, 9, 1, 4], [7, 2, 8, 9, 9, 3, 5], [16, 14, 10, 12, 15], [6, 13]];
        var pairs = TukeyTest.PairwiseMeans(groups).Comparisons;
        foreach (var (index, pair) in pairs.Index())
        {
            // At a level just below one minus the p-value the interval leaves out zero, and just above it does not.
            foreach (var change in new[] { 1e-6, 1e-9 })
            {
                Assert.False(HoldsZero(1.0 - (pair.PValue * (1.0 + change))));
                Assert.True(HoldsZero(1.0 - (pair.PValue * (1.0 - change))));
            }

            bool HoldsZero(double level)
            {
                var (lower, upper) = TukeyTest.PairwiseMeans(groups, level).Comparisons[index].ConfidenceInterval;
                return lower <= 0.0 && upper >= 0.0;
            }
        }
    }

    [Fact]
    public void EqualMeansGiveAPValueOfOne()
    {
        var pairs = TukeyTest.PairwiseMeans<double>([[1, 3], [0, 2, 4], [5, 9]]).Comparisons;
        Assert.Equal(0.0, pairs[0].Difference);
        Assert.Equal(1.0, pairs[0].PValue);
        Assert.Equal(-pairs[0].ConfidenceInterval.Lower, pairs[0].ConfidenceInterval.Upper);
        Assert.True(pairs[1].PValue < 1.0);
    }

    [Fact]
    public void GroupsWithoutSpreadGiveTheDifferenceAlone()
    {
        // Three tenths add up to more than 0.3 in a double, which must not look like spread.
        var test = TukeyTest.PairwiseMeans<double>([[0.1, 0.1, 0.1], [0.1], [0.4, 0.4]]);
        Assert.Equal(0.0, test.PooledVariance);
        Assert.Equal(3, test.DegreesOfFreedom);

        Assert.Equal((0.0, 0.0), (test.Comparisons[0].Difference, test.Comparisons[0].StandardError));
        Assert.True(double.IsNaN(test.Comparisons[0].PValue));
        Assert.Equal((0.0, 0.0), test.Comparisons[0].ConfidenceInterval);

        var difference = 0.1 - 0.4;
        Assert.Equal(difference, test.Comparisons[1].Difference);
        Assert.Equal(0.0, test.Comparisons[1].PValue);
        Assert.Equal((difference, difference), test.Comparisons[1].ConfidenceInterval);
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(-1000)]
    [InlineData(-1060)]
    public void ScalingEveryValueChangesNoPValue(int exponent)
    {
        // The squares of these values are out of the range of a double.
        double[][] groups = [[4, 9, 1, 4], [7, 2, 8, 9], [16, 14, 10, 12, 15]];
        var expected = TukeyTest.PairwiseMeans(groups).Comparisons;
        var scaled = Array.ConvertAll(groups, g => Array.ConvertAll(g, v => Math.ScaleB(v, exponent)));
        foreach (var (pair, other) in expected.Zip(TukeyTest.PairwiseMeans(scaled).Comparisons))
        {
            AssertClose(pair.PValue, other.PValue, ProbabilityTolerance);

            // The smallest numbers have fewer digits.
            var tolerance = exponent < -1022 ? 0.05 : ProbabilityTolerance;
            AssertClose(pair.Difference, Math.ScaleB(other.Difference, -exponent), tolerance);
            AssertClose(pair.ConfidenceInterval.Lower, Math.ScaleB(other.ConfidenceInterval.Lower, -exponent), tolerance);
        }
    }

    [Theory]
    [InlineData(-308)]
    [InlineData(-324)]
    [InlineData(-330)]
    [InlineData(-398)]
    [InlineData(-6170)]
    public void DecimalsTooSmallForADoubleKeepTheirPValues(int exponent)
    {
        double[][] groups = [[4, 9, 1, 4], [7, 2, 8, 9], [16, 14, 10, 12, 15], [3, 3]];
        Check<Decimal128>();

        if (exponent >= -398)
        {
            Check<Decimal64>();
        }

        void Check<T>()
            where T : struct, INumber<T>
        {
            var unit = T.Parse($"1e{exponent}", CultureInfo.InvariantCulture);
            var scaled = Array.ConvertAll(groups, g => Array.ConvertAll(g, v => T.CreateChecked(v) * unit));

            foreach (var count in new[] { 2, 4 })
            {
                var expected = TukeyTest.PairwiseMeans(groups[..count]).Comparisons;
                var actual = TukeyTest.PairwiseMeans(scaled[..count]).Comparisons;
                Assert.Equal(expected.Count, actual.Count);

                foreach (var (pair, other) in expected.Zip(actual))
                {
                    AssertClose(pair.PValue, other.PValue, ProbabilityTolerance);
                }
            }
        }
    }

    [Fact]
    public void ADistantGroupDoesNotHideTheOthers()
    {
        // The third group sets a scale on which the squares of the other deviations vanish.
        var test = TukeyTest.PairwiseMeans<double>([[1, 2, 3], [3, 4, 5], [1e200, 1e200]]);
        Assert.Equal(-2.0, test.Comparisons[0].Difference);
        Assert.Equal(4.0 / 5.0, test.PooledVariance, 1e-15);
        Assert.InRange(test.Comparisons[0].PValue, 0.05, 0.15);
        Assert.Equal(0.0, test.Comparisons[1].PValue);
    }

    [Fact]
    public void SmallDifferencesBetweenLargeNumbersAreKept()
    {
        long[][] small = [[1, 2, 3], [3, 4, 5], [2, 7]];
        var expected = TukeyTest.PairwiseMeans(small).Comparisons;

        // Neighbors of this size are equal as doubles.
        const long Large = 1L << 60;
        AssertSame(TukeyTest.PairwiseMeans(Array.ConvertAll(small, g => Array.ConvertAll(g, v => v + Large))));
        AssertSame(TukeyTest.PairwiseMeans(
            Array.ConvertAll(small, g => Array.ConvertAll(g, v => v + 10_000_000_000_000_000_000_000m))));
        AssertSame(TukeyTest.PairwiseMeans(
            Array.ConvertAll(small, g => Array.ConvertAll(g, v => v + BigInteger.Pow(10, 400)))));

        void AssertSame(TukeyTestResult test)
        {
            foreach (var (pair, other) in expected.Zip(test.Comparisons))
            {
                AssertClose(pair.Difference, other.Difference, Tolerance);
                AssertClose(pair.StandardError, other.StandardError, Tolerance);
                AssertClose(pair.PValue, other.PValue, ProbabilityTolerance);
            }
        }
    }

    [Fact]
    public void AStandardErrorThatRoundsToZeroStillWidensTheInterval()
    {
        // For values of one in place of the smallest double, the interval is -2.706 to 0.706.
        const double E = double.Epsilon;
        var unit = TukeyTest.PairwiseMeans<double>([[0, 1], [0, 0], [1, 1]]).Comparisons[2];
        Assert.Equal(-2.706, unit.ConfidenceInterval.Lower, 5e-4);
        Assert.Equal(0.706, unit.ConfidenceInterval.Upper, 5e-4);

        var pair = TukeyTest.PairwiseMeans<double>([[0, E], [0, 0], [E, E]]).Comparisons[2];
        Assert.Equal(-E, pair.Difference);
        AssertClose(unit.PValue, pair.PValue, ProbabilityTolerance);
        Assert.Equal((-3 * E, E), pair.ConfidenceInterval);
    }

    [Fact]
    public void TheSpreadOfAnotherGroupDoesNotRoundADifference()
    {
        // A double cannot hold these neighbors.
        var a = (Int128.One << 110) + (Int128.One << 55);
        foreach (var spread in new[] { Int128.One, Int128.One << 60, Int128.One << 100 })
        {
            var test = TukeyTest.PairwiseMeans<Int128>([[a], [a + 1], [0, spread]]);
            Assert.Equal(-1.0, test.Comparisons[0].Difference);
        }
    }

    [Fact]
    public void TwoGroupsMatchATTestAtTheEndsOfTheRange()
    {
        // The statistic is finite, and √2 times it is not.
        double[] x = [-0.5, 0.5];
        double[] y = [1.5e308];
        var expected = TTest.TwoSample(x, y, equalVariances: true).PValue;
        Assert.InRange(expected, 1e-309, 1e-308);
        Assert.Equal(expected, TukeyTest.PairwiseMeans([x, y]).Comparisons[0].PValue);

        x = [-1e300, 1e300];
        y = [0, 0];
        var (lower, upper) = TTest.TwoSample(x, y, equalVariances: true).GetConfidenceInterval(double.Epsilon);
        var interval = TukeyTest.PairwiseMeans([x, y], double.Epsilon).Comparisons[0].ConfidenceInterval;
        AssertClose(lower, interval.Lower, ProbabilityTolerance);
        AssertClose(upper, interval.Upper, ProbabilityTolerance);
    }

    [Fact]
    public void AHugeStatisticOfThreeGroupsKeepsItsPValue()
    {
        // With one degree of freedom a small p-value is inversely proportional to the statistic.
        var near = TukeyTest.PairwiseMeans<double>([[-0.5, 0.5], [1.5e298], [0]]).Comparisons[0].PValue;
        var far = TukeyTest.PairwiseMeans<double>([[-0.5, 0.5], [1.5e308], [0]]).Comparisons[0].PValue;
        AssertClose(near, far * 1e10, 1e-5);
    }

    [Fact]
    public void ThePooledVarianceCanLeaveTheRangeAlone()
    {
        double[][] groups = [[4, 9, 1, 4], [7, 2, 8, 9], [16, 14, 10, 12, 15]];
        foreach (var (scale, variance) in new[] { (1e-170, 0.0), (1e300, double.PositiveInfinity) })
        {
            var test = TukeyTest.PairwiseMeans(Array.ConvertAll(groups, g => Array.ConvertAll(g, v => v * scale)));
            Assert.Equal(variance, test.PooledVariance);
            Assert.All(test.Comparisons, pair => Assert.True(pair.StandardError > 0.0 && double.IsFinite(pair.StandardError)));
        }
    }

    [Fact]
    public void ADifferenceTooLargeForADoubleIsTreatedAsInATTest()
    {
        var huge = BigInteger.Pow(10, 400);
        var pairs = TukeyTest.PairwiseMeans<BigInteger>([[1, 2], [huge, huge + 3], [2, 5]]).Comparisons;
        var expected = TTest.TwoSample<BigInteger, BigInteger>([1, 2], [huge, huge + 3], equalVariances: true);
        Assert.Equal(expected.Estimate, pairs[0].Difference);
        Assert.Equal(expected.PValue, pairs[0].PValue);
        Assert.Equal(expected.GetConfidenceInterval(), pairs[0].ConfidenceInterval);

        // The pair of ordinary size is not affected.
        Assert.Equal(-2.0, pairs[1].Difference);
        Assert.True(double.IsFinite(pairs[1].ConfidenceInterval.Lower) && pairs[1].PValue > 0.0);

        // All the pairs share the spread within the groups.
        var spread = TukeyTest.PairwiseMeans<BigInteger>([[1, 2], [0, huge], [5, 6]]);
        Assert.True(double.IsNaN(spread.PooledVariance));
        Assert.All(spread.Comparisons, pair => Assert.True(double.IsNaN(pair.PValue) && double.IsNaN(pair.StandardError)));
    }

    [Fact]
    public void TooManyValuesOrPairsAreRefused()
    {
        // One array stands for every group, so these need little memory.
        var values = Enumerable.Repeat(new byte[1024], 1 << 21).ToArray();
        Assert.Throws<OverflowException>(() => TukeyTest.PairwiseMeans(values));
        var pairs = Enumerable.Repeat(new byte[] { 1, 2 }, 70_000).ToArray();
        Assert.Throws<OverflowException>(() => TukeyTest.PairwiseMeans(pairs));
    }

    [Fact]
    public void EveryInputTypeGivesTheSameResult()
    {
        int[][] groups = [[4, 9, 1], [7, 2, 8, 9], [6, 4]];
        var expected = TukeyTest.PairwiseMeans(groups, 0.9);
        IReadOnlyList<IReadOnlySeries<int>> series = [.. groups.Select(g => Series.Create(g))];
        Assert.Equal(expected.Comparisons, TukeyTest.PairwiseMeans(series, 0.9).Comparisons);
        Assert.Equal(
            expected.Comparisons,
            TukeyTest.PairwiseMeans(Array.ConvertAll(groups, g => Array.ConvertAll(g, v => (double)v)), 0.9).Comparisons);
    }

    [Fact]
    public void TheComparisonsCannotBeChanged()
    {
        var pairs = TukeyTest.PairwiseMeans<double>([[1, 2], [3, 4]]).Comparisons;
        Assert.IsNotType<TukeyComparison[]>(pairs);
        Assert.Throws<NotSupportedException>(() => ((IList<TukeyComparison>)pairs)[0] = default);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void AValueThatIsNotFiniteIsRefused(double value)
    {
        Assert.Throws<NumericsArgumentException>(
            "groups", () => TukeyTest.PairwiseMeans<double>([[1, 2], [3, value], [4, 5]]));
        Assert.Throws<NumericsArgumentException>(
            "groups", () => TukeyTest.PairwiseMeans([Series.Create([1.0, value]), Series.Create([2.0])]));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(1.0)]
    [InlineData(-0.5)]
    [InlineData(95.0)]
    [InlineData(double.NaN)]
    public void ALevelOutsideZeroToOneIsRefused(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            "level", () => TukeyTest.PairwiseMeans<double>([[1, 2], [3, 4]], value));
    }

    [Fact]
    public void GroupsThatTheTestCannotTakeAreRefused()
    {
        Assert.Throws<NumericsArgumentException>("groups", () => TukeyTest.PairwiseMeans(Array.Empty<double[]>()));
        Assert.Throws<NumericsArgumentException>("groups", () => TukeyTest.PairwiseMeans<double>([[1, 2]]));
        Assert.Throws<NumericsArgumentException>("groups", () => TukeyTest.PairwiseMeans<double>([[1, 2], []]));

        // Nothing is left to estimate the variance from.
        Assert.Throws<NumericsArgumentException>("groups", () => TukeyTest.PairwiseMeans<double>([[1], [2], [3]]));
        Assert.Throws<ArgumentNullException>("groups", () => TukeyTest.PairwiseMeans((double[][])null!));
        Assert.Throws<ArgumentNullException>(
            "groups", () => TukeyTest.PairwiseMeans((IReadOnlyList<IReadOnlySeries<double>>)null!));
        Assert.Throws<ArgumentNullException>("groups", () => TukeyTest.PairwiseMeans(new double[][] { [1, 2], null! }));
    }

    private static void AssertClose(double expected, double actual, double tolerance)
    {
        Assert.True(
            Math.Abs(actual - expected) <= tolerance * Math.Abs(expected),
            FormattableString.Invariant($"Expected {expected:R}, got {actual:R}."));
    }
}
