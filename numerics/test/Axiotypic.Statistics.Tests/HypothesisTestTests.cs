// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

/// <summary>Checks a paired t test against R, and the edge cases and errors of the hypothesis tests.</summary>
public sealed class HypothesisTestTests
{
    private static readonly double[] s_sample = [4.0, 5.5, 6.0, 7.5, 9.0];

    [Fact]
    public void Paired_MatchesAPublishedExample()
    {
        // The sleep data of Student (1908), with the extra hours that two drugs gave ten patients.
        // ReferenceValues/intervals.R uses t.test.
        var reference = ReferenceFile.Find(ReferenceFile.Load("intervals.json").GetProperty("cases"), "pairedT");
        double[] first = [0.7, -1.6, -0.2, -1.2, -0.1, 3.4, 3.7, 0.8, 0.0, 2.0];
        double[] second = [1.9, 0.8, 1.1, 0.1, -0.1, 4.4, 5.5, 1.6, 4.6, 3.4];

        var result = TTest.Paired(first, second);
        var (lower, upper) = result.GetConfidenceInterval();

        Assert.Equal(reference.GetProperty("statistic").GetDouble(), result.Statistic, 1e-12);
        Assert.Equal(9.0, result.DegreesOfFreedom);
        Assert.Equal(reference.GetProperty("pValue").GetDouble(), result.PValue, 1e-12);
        Assert.Equal(-1.58, result.Estimate, 1e-12);
        Assert.Equal(reference.GetProperty("lower").GetDouble(), lower, 1e-12);
        Assert.Equal(reference.GetProperty("upper").GetDouble(), upper, 1e-12);
    }

    [Theory]
    [InlineData(AlternativeHypothesis.TwoSided)]
    [InlineData(AlternativeHypothesis.Greater)]
    [InlineData(AlternativeHypothesis.Less)]
    public void ConfidenceInterval_EndsWhereTheTestChangesItsMind(AlternativeHypothesis alternative)
    {
        double[] other = [1.0, 2.5, 2.0, 4.0];

        foreach (var level in new[] { 0.2, 0.9, 0.999 })
        {
            var (low, high) = TTest.OneSample(s_sample, 0.0, alternative).GetConfidenceInterval(level);
            var (lower, upper) = TTest.TwoSample(s_sample, other, 0.0, alternative)
                .GetConfidenceInterval(level);

            if (alternative == AlternativeHypothesis.Less)
            {
                Assert.Equal((double.NegativeInfinity, double.NegativeInfinity), (low, lower));
            }
            else
            {
                CheckEndpoint(low, lower);
            }

            if (alternative == AlternativeHypothesis.Greater)
            {
                Assert.Equal((double.PositiveInfinity, double.PositiveInfinity), (high, upper));
            }
            else
            {
                CheckEndpoint(high, upper);
            }

            void CheckEndpoint(double mean, double difference)
            {
                Assert.Equal(1.0 - level, TTest.OneSample(s_sample, mean, alternative).PValue, 1e-12);
                Assert.Equal(1.0 - level, TTest.TwoSample(s_sample, other, difference, alternative).PValue, 1e-12);
            }
        }
    }

    [Fact]
    public void ConfidenceInterval_OfATinyLevel_IsFinite()
    {
        // One less this level rounds to one. Far from zero, the tail of the t distribution with four degrees of
        // freedom is 3 / t⁴.
        const double Level = 1e-17;
        var both = TTest.OneSample(s_sample, 0.0).GetConfidenceInterval(Level);
        var greater = TTest.OneSample(s_sample, 0.0, AlternativeHypothesis.Greater);
        var less = TTest.OneSample(s_sample, 0.0, AlternativeHypothesis.Less);
        var margin = Math.Pow(3.0 / Level, 0.25) * greater.StandardError;

        Assert.Equal((greater.Estimate, greater.Estimate), both);
        Assert.Equal(greater.Estimate + margin, greater.GetConfidenceInterval(Level).Lower, 1e-7 * margin);
        Assert.Equal(less.Estimate - margin, less.GetConfidenceInterval(Level).Upper, 1e-7 * margin);
    }

    [Fact]
    public void OneSidedInterval_OfAConstantSample_KeepsTheEstimateAtTinyLevels()
    {
        // With one degree of freedom the critical value exceeds the range of a double.
        double[] sample = [3, 3];
        var greater = TTest.OneSample(sample, 1, AlternativeHypothesis.Greater);
        var less = TTest.OneSample(sample, 1, AlternativeHypothesis.Less);
        Assert.Equal((3.0, double.PositiveInfinity), greater.GetConfidenceInterval(double.Epsilon));
        Assert.Equal((double.NegativeInfinity, 3.0), less.GetConfidenceInterval(double.Epsilon));
    }

    [Fact]
    public void TwoSample_EqualMeansKeepASmallTestedDifference()
    {
        // Each mean has a standard error of 2^971. Scaling the tested difference
        // by the largest observation would erase it before dividing by the error.
        var center = Math.ScaleB(1.0, 1023);
        var step = Math.ScaleB(1.0, 971);
        double[] sample = [center - step, center + step];
        var result = TTest.TwoSample(sample, sample, Math.ScaleB(1.0, -56));
        Assert.Equal(Math.ScaleB(-1.0 / Math.Sqrt(2.0), -1027), result.Statistic, 2 * double.Epsilon);
    }

    [Fact]
    public void StandardError_DoesNotDependOnTheValueTested()
    {
        double[] small = [1e-200, 2e-200, 4e-200];
        double[] other = [3e-200, 5e-200, 4e-200];

        Check(TTest.OneSample(small, 0.0), TTest.OneSample(small, 1e150));
        Check(TTest.Paired(small, other), TTest.Paired(small, other, 1e150));
        Check(TTest.TwoSample(small, other), TTest.TwoSample(small, other, 1e150));

        static void Check(TTestResult expected, TTestResult actual)
        {
            Assert.True(expected.StandardError > 0.0);
            Assert.Equal(expected.StandardError, actual.StandardError);
            Assert.Equal(expected.GetConfidenceInterval(), actual.GetConfidenceInterval());
            Assert.Equal(double.NegativeInfinity, actual.Statistic);
        }
    }

    [Fact]
    public void ConfidenceInterval_KeepsAnEndThatFits()
    {
        // The margin is 3.08 standard errors, which is more than the largest double. The lower end is not.
        var result = TTest.OneSample([0.0, 1.2e308], 0.0);
        var (lower, upper) = result.GetConfidenceInterval(0.8);

        Assert.Equal(-1.2466e308, lower, 1e304);
        Assert.Equal(double.PositiveInfinity, upper);
    }

    [Fact]
    public void Paired_WithALargeEqualPair_KeepsTheOtherDifferences()
    {
        var result = TTest.Paired([1e300, 1e-100, 2e-100], [1e300, 0.0, 0.0]);

        Assert.Equal(Math.Sqrt(3.0), result.Statistic, 1e-14);
        Assert.Equal(1e-100, result.Estimate, 1e-114);
        Assert.Equal(1e-100 / Math.Sqrt(3.0), result.StandardError, 1e-114);
    }

    [Fact]
    public void Paired_WithADifferenceThatOverflows_GivesTheResult()
    {
        // The differences are 3e308, which is more than the largest double, and two zeros.
        var result = TTest.Paired([1.5e308, 0.0, 1e308], [-1.5e308, 0.0, 1e308], 5e307);

        Assert.Equal(0.5, result.Statistic, 1e-14);
        Assert.Equal(1e308, result.Estimate, 1e294);
        Assert.Equal(1e308, result.StandardError, 1e294);
    }

    [Fact]
    public void TTests_KeepUnitDifferencesAt128BitLimits()
    {
        Int128[] signed = [Int128.MaxValue - 2, Int128.MaxValue - 1, Int128.MaxValue - 1, Int128.MaxValue];
        var boundary = UInt128.One << 127;
        UInt128[] unsigned = [boundary, boundary, boundary, boundary];
        var reference = TTest.OneSample([-3.0, -2.0, -2.0, -1.0], 0.0);

        Assert.Equal(-2.0, TTest.Paired(signed, unsigned).Estimate);
        Assert.Equal(2.0, TTest.Paired(unsigned, signed).Estimate);
        Assert.Equal(reference.Statistic, TTest.TwoSample(signed, unsigned).Statistic, 1e-14);
        Assert.Equal(-reference.Statistic, TTest.TwoSample(unsigned, signed).Statistic, 1e-14);

        UInt128[] left = [UInt128.MaxValue, UInt128.MaxValue];
        UInt128[] right = [UInt128.MaxValue - 1, UInt128.MaxValue - 1];
        Assert.Equal(1.0, TTest.Paired(left, right).Estimate);
        Assert.Equal(1.0, TTest.TwoSample(left, right).Estimate);

        decimal[] maximum = [decimal.MaxValue, decimal.MaxValue];
        Int128[] above = [Int128.One << 96, Int128.One << 96];
        Assert.Equal(-1.0, TTest.Paired(maximum, above).Estimate);
        Assert.Equal(-1.0, TTest.TwoSample(maximum, above).Estimate);
    }

    [Theory]
    [InlineData(120)]
    [InlineData(1100)]
    public void IntegersTooLongForADouble_KeepTheirDifferences(int power)
    {
        // Half a step between doubles away from one, or beyond them all.
        var h = (BigInteger.One << power) + (BigInteger.One << (power - 53)) + 1;
        BigInteger[] x = [h + 1, h + 3, h + 5];
        BigInteger[] y = [h, h + 1, h + 2];

        // The differences are 1, 2 and 3. With two degrees of freedom, the p-value is 1 - t / √(t² + 2).
        var paired = TTest.Paired(x, y);
        Assert.Equal(2.0, paired.Estimate);
        Assert.Equal(Math.Sqrt(1.0 / 3.0), paired.StandardError, 1e-15);
        Assert.Equal(Math.Sqrt(12.0), paired.Statistic, 1e-14);
        Assert.Equal(1.0 - Math.Sqrt(12.0 / 14.0), paired.PValue, 1e-14);

        // The variances are 4 and 1, and each sample has three values.
        var welch = TTest.TwoSample(x, y);
        Assert.Equal(2.0, welch.Estimate, 1e-15);
        Assert.Equal(Math.Sqrt(5.0 / 3.0), welch.StandardError, 1e-15);
        Assert.Equal(2.0 / Math.Sqrt(5.0 / 3.0), welch.Statistic, 1e-14);
        Assert.Equal(50.0 / 17.0, welch.DegreesOfFreedom, 1e-14);

        var pooled = TTest.TwoSample(x, y, equalVariances: true);
        Assert.Equal(welch.Statistic, pooled.Statistic, 1e-14);
        Assert.Equal(4.0, pooled.DegreesOfFreedom);

        // Exchanging the samples negates the statistic. Changing the tested difference leaves the interval alone.
        Assert.Equal(-paired.Statistic, TTest.Paired(y, x).Statistic, 1e-14);
        Assert.Equal(-welch.Statistic, TTest.TwoSample(y, x).Statistic, 1e-14);
        Assert.Equal(0.0, TTest.TwoSample(x, y, 2.0).Statistic, 1e-14);
        Assert.Equal(double.NegativeInfinity, TTest.TwoSample(x, y, double.PositiveInfinity).Statistic);
        Assert.Equal(welch.GetConfidenceInterval(), TTest.TwoSample(x, y, 1e300).GetConfidenceInterval());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(60)]
    public void LongIntegersOnBothSidesOfZero_DoNotWrap(int power)
    {
        // Their difference is a little less than 2¹²⁸, which does not fit in the type. The further from its limits, the
        // more the mean of a sample differs from the nearest double.
        var inset = Int128.One << power;
        Int128[] high = [Int128.MaxValue - inset, Int128.MaxValue - inset - 1, Int128.MaxValue - inset - 2];
        Int128[] low = [Int128.MinValue + inset, Int128.MinValue + inset + 1, Int128.MinValue + inset + 2];
        var range = Math.ScaleB(1.0, 128);
        var error = Math.Sqrt(2.0 / 3.0);

        var result = TTest.TwoSample(high, low);
        Assert.Equal(range, result.Estimate);
        Assert.Equal(range / error, result.Statistic, range * 1e-15);
        Assert.Equal(-range, TTest.TwoSample(low, high).Estimate);
        Assert.Equal(range, TTest.Paired(high, low).Estimate);
        Assert.Equal(-range, TTest.Paired(low, high).Estimate);

        // The smallest value has no opposite.
        Int128[] small = [-1, 0, 1];
        Assert.Equal(-0.5 * range, TTest.TwoSample(low, small).Estimate);
        Assert.Equal(-(double)(inset + 1) / error, TTest.TwoSample(small, low, 0.5 * range).Statistic, (double)inset * 1e-14);
    }

    [Fact]
    public void EqualLongIntegers_KeepAGapOfOne()
    {
        var h = (Int128.One << 120) + (Int128.One << 66);
        Int128[] lower = [h, h, h];
        Int128[] upper = [h + 1, h + 1];

        foreach (var equalVariances in new[] { false, true })
        {
            var result = TTest.TwoSample(upper, lower, equalVariances: equalVariances);
            Assert.Equal((1.0, 0.0), (result.Estimate, result.StandardError));
            Assert.Equal((double.PositiveInfinity, 0.0), (result.Statistic, result.PValue));
            Assert.Equal(double.NaN, TTest.TwoSample(upper, lower, 1.0, equalVariances: equalVariances).Statistic);

            var same = TTest.TwoSample(lower, lower, equalVariances: equalVariances);
            Assert.Equal((0.0, double.NaN), (same.Estimate, same.Statistic));
        }
    }

    [Fact]
    public void TwoSample_OfLongIntegersWithOneBelowTheRest_KeepsItsDigits()
    {
        // Measured from the smallest value, the means are 3 - (3 / 20,000) and 3 - (3 / 15,000). Each rounds by up to
        // 2e-16, which must not reach their difference.
        var h = (Int128.One << 120) + (Int128.One << 66);
        Int128[] x = [h, .. Enumerable.Repeat(h + 3, 19_999)];
        Int128[] y = [h, .. Enumerable.Repeat(h + 3, 14_999)];

        Assert.Equal(5e-5, TTest.TwoSample(x, y).Estimate, 5e-18);
    }

    [Fact]
    public void DecimalsTooLargeForADouble_KeepTheirDifferences()
    {
        // The unit is 1e300, so the differences fit in a double and the values do not.
        int[] near = [0, 3, 4, 9];
        int[] other = [2, 7, 5, 11];
        var (x, y) = (Array.ConvertAll(near, Far), Array.ConvertAll(other, Far));
        Assert.Equal(double.PositiveInfinity, double.CreateChecked(x[0]));

        foreach (var difference in new[] { 0.0, -1.0 })
        {
            Check(TTest.Paired(near, other, difference), TTest.Paired(x, y, difference * 1e300));
            Check(TTest.TwoSample(near, other, difference), TTest.TwoSample(x, y, difference * 1e300));
        }

        static Decimal128 Far(int value)
        {
            return Decimal128.CreateChecked(1_000_000_000_000 + value) * Decimal128.CreateChecked(1e300);
        }

        static void Check(TTestResult expected, TTestResult actual)
        {
            Assert.Equal(expected.Statistic, actual.Statistic, 1e-13);
            Assert.Equal(expected.PValue, actual.PValue, 1e-13);
            Assert.Equal(expected.Estimate, actual.Estimate / 1e300, 1e-13);
            Assert.Equal(expected.StandardError, actual.StandardError / 1e300, 1e-13);
        }
    }

    [Theory]
    [InlineData("1e-300")]
    [InlineData("1e-318")]
    [InlineData("1e-324")]
    [InlineData("1e-325")]
    [InlineData("1e-397")]
    public void DecimalsTooSmallForADouble_KeepTheirStatistics(string scale)
    {
        var unit = Decimal64.Parse(scale, CultureInfo.InvariantCulture);
        Decimal64[] x = [0 * unit, 6 * unit];
        Decimal64[] y = [17 * unit, 23 * unit];

        // The means are 3 and 20 and each variance is 18, so t is -17 / √18. With two degrees of freedom the p-value is
        // 1 - |t| / √(t² + 2).
        foreach (var equal in new[] { false, true })
        {
            var test = TTest.TwoSample<Decimal64, Decimal64>(x, y, equalVariances: equal);
            Assert.Equal(-17.0 / Math.Sqrt(18.0), test.Statistic, 1e-14);
            Assert.Equal(2.0, test.DegreesOfFreedom, 1e-14);
            Assert.Equal(1.0 - (17.0 / Math.Sqrt(325.0)), test.PValue, 1e-14);
        }

        // The mean is 5 and the variance 13.
        Assert.Equal(5.0 / Math.Sqrt(13.0 / 3.0), TTest.OneSample([1 * unit, 6 * unit, 8 * unit], 0.0).Statistic, 1e-14);

        // The differences are 1, 4 and 7, with a variance of 9.
        Decimal64[] before = [0 * unit, 2 * unit, 1 * unit];
        Assert.Equal(
            4.0 / Math.Sqrt(3.0), TTest.Paired([1 * unit, 6 * unit, 8 * unit], before).Statistic, 1e-14);
    }

    [Fact]
    public void TwoSample_OfADifferenceThatADecimalTypeRounds_KeepsItsDigits()
    {
        // A Decimal64 has 16 digits, so it can hold these values but not the differences tested.
        const long Origin = 1_400_000_000_000_000_000;
        const long Gap = 100_000_000_000_000;
        var error = 1_000.0 * Math.Sqrt(2.0 / 3.0);
        Decimal64[] x = [(Decimal64)(Origin - 1_000), (Decimal64)Origin, (Decimal64)(Origin + 1_000)];
        Decimal64[] small = [-1_000, 0, 1_000];
        Decimal64[] near = Array.ConvertAll(x, v => v - (Decimal64)Gap);

        var result = TTest.TwoSample(x, small, Origin + 768);
        Assert.Equal((double)Origin, result.Estimate);
        Assert.Equal(-768.0 / error, result.Statistic, 1e-14);
        Assert.Equal(-0.75 / error, TTest.TwoSample(x, near, Gap + 0.75).Statistic, 1e-17);

        // Without any spread, only the sign counts. The means differ by 384 less than this.
        var high = Decimal64.Parse("1.000500000000001e22", CultureInfo.InvariantCulture);
        var low = Decimal64.Parse("1e22", CultureInfo.InvariantCulture);
        var constant = TTest.TwoSample([high, high], [low, low], 5_000_000_000_010_000_384.0);
        Assert.Equal((double.NegativeInfinity, 0.0), (constant.Statistic, constant.PValue));
    }

    [Fact]
    public void Paired_OfLongDifferencesThatFitInADouble_KeepsTheirSpread()
    {
        // The differences are 2⁵³ and 2⁵³ + 2. The second has a value of x that differs from the first value of y by
        // 2⁵³ + 5, which a double cannot hold.
        const long Gap = 1L << 53;
        var h = Int128.One << 106;
        Check([h + Gap, h + Gap + 5], [h, h + 3]);

        var origin = (decimal)(Int128.One << 95);
        Check([origin + Gap, origin + Gap + 5], [origin, origin + 3]);

        static void Check<T>(T[] x, T[] y)
            where T : struct, INumber<T>
        {
            var forward = TTest.Paired(x, y, Gap);
            Assert.Equal((1.0, 1.0), (forward.Statistic, forward.StandardError));
            var backward = TTest.Paired(y, x, -Gap);
            Assert.Equal((-1.0, 1.0), (backward.Statistic, backward.StandardError));
        }
    }

    [Fact]
    public void ComplexNumbers_WithRealDifferences_GiveNaN()
    {
        Complex[] x = [new(2, 1), new(4, 1), new(6, 1)];
        Complex[] y = [new(1, 1), new(2, 1), new(3, 1)];
        Assert.Equal(double.NaN, TTest.Paired(x, y).Statistic);
        Assert.Equal(double.NaN, TTest.TwoSample(x, y).Statistic);

        // A double might not hold integers from 2⁵³, so the test subtracts them in another way.
        Int128[] whole = [1L << 53, 1L << 53, 1L << 53];
        Assert.Equal(double.NaN, TTest.Paired(whole, x).Statistic);
        Assert.Equal(double.NaN, TTest.Paired(x, whole).Statistic);
        Assert.Equal(double.NaN, TTest.TwoSample(whole, x).Statistic);
        Assert.Equal(double.NaN, TTest.TwoSample(x, whole).Statistic);

        // Those without an imaginary part are ordinary numbers.
        x = Array.ConvertAll(x, v => new Complex(v.Real, 0));
        y = Array.ConvertAll(y, v => new Complex(v.Real, 0));
        Assert.Equal(Math.Sqrt(12.0), TTest.Paired(x, y).Statistic, 1e-14);
        Assert.Equal(2.0 / Math.Sqrt(5.0 / 3.0), TTest.TwoSample(x, y).Statistic, 1e-14);
    }

    [Fact]
    public void ANumberTypeThatCannotReadADouble_KeepsItsDifferencesBeyondOne()
    {
        var h = BigInteger.One << 1100;
        OneWayNumber<BigInteger, double>[] x = [new(h + 1), new(h + 3), new(h + 5)];
        OneWayNumber<BigInteger, double>[] y = [new(h), new(h + 1), new(h + 2)];

        Assert.Equal(Math.Sqrt(12.0), TTest.Paired(x, y).Statistic, 1e-14);
        Assert.Equal(2.0 / Math.Sqrt(5.0 / 3.0), TTest.TwoSample(x, y).Statistic, 1e-14);
        Assert.Equal(1.0 / Math.Sqrt(5.0 / 3.0), TTest.TwoSample(x, y, 1.0).Statistic, 1e-14);
    }

    [Fact]
    public void LargeSignedAndUnsignedSamples_KeepTheGapAcrossTheSignedLimit()
    {
        long[] x = [long.MaxValue - 2, long.MaxValue - 1, long.MaxValue - 1, long.MaxValue];
        ulong[] y = [1UL << 63, 1UL << 63, 1UL << 63, 1UL << 63];
        var reference = TTest.OneSample([-3.0, -2.0, -2.0, -1.0], 0.0);

        Check(TTest.TwoSample(x, y), 1);
        Check(TTest.TwoSample(y, x), -1);
        Check(TTest.Paired(x, y), 1);
        Check(TTest.Paired(y, x), -1);
        Check(TTest.OneSample(x, 1UL << 63), 1, checkEstimate: false);

        void Check(TTestResult result, int sign, bool checkEstimate = true)
        {
            if (checkEstimate)
            {
                Assert.Equal(sign * reference.Estimate, result.Estimate);
            }
            Assert.Equal(sign * reference.Statistic, result.Statistic, 1e-14);
            Assert.Equal(reference.PValue, result.PValue, 1e-14);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoSample_EqualLargeConstants_KeepASmallTestedDifference(bool pooled)
    {
        double[] constant = [1e200, 1e200];
        var result = TTest.TwoSample(constant, constant, 1e-200, equalVariances: pooled);

        Assert.Equal(0.0, result.Estimate);
        Assert.Equal(0.0, result.StandardError);
        Assert.Equal(double.NegativeInfinity, result.Statistic);
        Assert.Equal(0.0, result.PValue);
    }

    [Fact]
    public void TwoSample_WhenATestedDifferenceCancelsAConstant_KeepsTheOtherMean()
    {
        double[] tiny = [1e-200, 2e-200, 3e-200];
        double[] constant = [1e200, 1e200];
        var alone = TTest.OneSample(tiny, 0.0);

        var welch = TTest.TwoSample(tiny, constant, -1e200);
        var reversed = TTest.TwoSample(constant, tiny, 1e200);
        Assert.Equal(alone.Statistic, welch.Statistic, 1e-14);
        Assert.Equal(-alone.Statistic, reversed.Statistic, 1e-14);
        Assert.Equal(alone.PValue, welch.PValue, 1e-14);
        Assert.Equal(alone.PValue, reversed.PValue, 1e-14);

        var pooled = TTest.TwoSample(tiny, constant, -1e200, equalVariances: true);
        Assert.Equal(alone.Estimate / pooled.StandardError, pooled.Statistic, 1e-14);
    }

    [Fact]
    public void TwoSample_KeepsTheRatioWhenTheStandardErrorRoundsToZero()
    {
        double[] small = [0.0, double.Epsilon];
        double[] zero = [0.0, 0.0];
        var result = TTest.TwoSample(small, zero);

        Assert.Equal(1.0, result.Statistic, 1e-14);
        Assert.Equal(0.5, result.PValue, 1e-14);
    }

    [Fact]
    public void TwoSample_FarFromALargeConstant_KeepsItsStandardError()
    {
        double[] small = [1e-200, 2e-200, 3e-200];
        double[] constant = [1e200, 1e200];
        var alone = TTest.OneSample(small, 0.0);

        var welch = TTest.TwoSample(small, constant);
        Assert.Equal(alone.StandardError, welch.StandardError, 1e-214);
        Assert.Equal(2.0, welch.DegreesOfFreedom, 1e-14);
        Assert.Equal(double.NegativeInfinity, welch.Statistic);

        // Only the first sample contributes to the sum of squares. The pooled variance has three degrees of freedom.
        var pooled = TTest.TwoSample(small, constant, equalVariances: true);
        Assert.Equal(1e-200 * Math.Sqrt(2.0 / 3.0 * (5.0 / 6.0)), pooled.StandardError, 1e-214);
    }

    [Fact]
    public void TTests_OfAnotherNumberType_MatchThoseOfDoubles()
    {
        int[] whole = [3, 5, 8, 13];
        double[] numbers = [3.0, 5.0, 8.0, 13.0];
        NaInt<int>[] nullable = [3, 5, 8, 13];
        decimal[] decimals = [4.5m, 5.5m, 6.5m, 9m];
        double[] halves = [4.5, 5.5, 6.5, 9.0];

        Assert.Equal(TTest.OneSample(numbers, 4.0), TTest.OneSample(whole, 4.0));
        Assert.Equal(TTest.OneSample(numbers, 4.0), TTest.OneSample(nullable, 4.0));
        Assert.Equal(TTest.Paired(numbers, halves), TTest.Paired(whole, decimals));
        Assert.Equal(
            TTest.TwoSample(numbers, halves), TTest.TwoSample(whole, decimals));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1_000_000)]
    public void ValuesBeyondTheRangeOfADouble_KeepTheirStandardErrors(int unit)
    {
        // The mean does not fit in a double, so there is no statistic. The spread does fit.
        var h = BigInteger.One << 1100;
        int[] near = [0, 3 * unit, 4 * unit, 9 * unit];
        var far = Array.ConvertAll(near, v => h + v);

        var one = TTest.OneSample(far, 1.0);
        Assert.Equal(TTest.OneSample(near, 1.0).StandardError, one.StandardError, 1e-14 * unit);
        Assert.Equal((double.NaN, double.NaN), (one.Statistic, one.PValue));
        Assert.Equal(double.PositiveInfinity, one.Estimate);

        foreach (var equalVariances in new[] { false, true })
        {
            var expected = TTest.TwoSample(near, s_sample, equalVariances: equalVariances);
            var two = TTest.TwoSample(far, s_sample, equalVariances: equalVariances);
            Assert.Equal(expected.StandardError, two.StandardError, 1e-14 * unit);
            Assert.Equal(expected.DegreesOfFreedom, two.DegreesOfFreedom, 1e-13);
            Assert.Equal((double.NaN, double.NaN, double.NaN), (two.Statistic, two.PValue, two.Estimate));
        }

        // An estimate without a value has no interval, not even an infinite end of a one-sided one.
        var farther = Array.ConvertAll(far, v => 2 * v);
        var oneSided = TTest.TwoSample(far, farther, alternative: AlternativeHypothesis.Greater);
        Assert.Equal(double.NaN, oneSided.Estimate);
        Assert.Equal((double.NaN, double.NaN), oneSided.GetConfidenceInterval());
    }

    [Fact]
    public void EqualValuesBeyondTheRangeOfADouble_AreFartherThanAnyMean()
    {
        var h = BigInteger.One << 1100;
        BigInteger[] sample = [h, h, h];
        BigInteger[] negative = [-h, -h, -h];

        foreach (var mean in new[] { double.MinValue, -4.0, 0.0, 3.99, 4.0, double.MaxValue })
        {
            var above = TTest.OneSample(sample, mean);
            var below = TTest.OneSample(negative, mean, AlternativeHypothesis.Less);
            Assert.Equal((double.PositiveInfinity, 0.0), (above.Statistic, above.PValue));
            Assert.Equal((double.NegativeInfinity, 0.0), (below.Statistic, below.PValue));
        }

        Assert.Equal(double.NegativeInfinity, TTest.OneSample(sample, double.PositiveInfinity).Statistic);
        Assert.Equal(double.PositiveInfinity, TTest.OneSample(sample, double.NegativeInfinity).Statistic);
        Assert.Equal(double.NaN, TTest.OneSample(sample, double.NaN).Statistic);
    }

    [Fact]
    public void MeanWithinADouble_OfValuesBeyondIt_KeepsItsStatistic()
    {
        // Two to the power of 1024 is too large for a double. The mean of these is five eighths of it.
        var unit = BigInteger.One << 1023;
        var expected = TTest.OneSample([2, 1, 1, 1], 0.0);
        var actual = TTest.OneSample([2 * unit, unit, unit, unit], 0.0);
        Assert.Equal(5.0, actual.Statistic, 1e-14);
        Assert.Equal(expected.PValue, actual.PValue, 1e-14);
        Assert.Equal(Math.ScaleB(1.25, 1023), actual.Estimate);
        Assert.Equal(Math.ScaleB(0.25, 1023), actual.StandardError, Math.ScaleB(1e-15, 1023));

        // Only the upper end of the interval is too large.
        var (lower, upper) = actual.GetConfidenceInterval();
        Assert.Equal(expected.GetConfidenceInterval().Lower, Math.ScaleB(lower, -1023), 1e-14);
        Assert.Equal(double.PositiveInfinity, upper);
    }

    [Fact]
    public void MeanEqualToTheLargestDouble_OfValuesOnBothSidesOfIt_IsFound()
    {
        // The smaller value rounds up when it is converted. Adding half the range to that would overflow.
        var largest = (BigInteger)double.MaxValue;
        var distance = 3 * (BigInteger.One << 970);
        BigInteger[] sample = [largest - distance, largest + distance];

        var one = TTest.OneSample(sample, double.MaxValue);
        Assert.Equal((0.0, 1.0, double.MaxValue), (one.Statistic, one.PValue, one.Estimate));

        var two = TTest.TwoSample(sample, new[] { double.MaxValue, double.MaxValue });
        Assert.Equal((0.0, 1.0, 0.0), (two.Statistic, two.PValue, two.Estimate));
    }

    [Fact]
    public void IntervalOfAnEstimateTooLargeForADouble_IsInfiniteOnlyIfItsEndsAre()
    {
        // In this unit the interval is from -1.9 to 10.9, so an infinite lower end would be false.
        var unit = BigInteger.One << 1022;
        var wide = TTest.OneSample([4 * unit, 5 * unit], 0.0);
        Assert.Equal(double.PositiveInfinity, wide.Estimate);
        Assert.Equal((double.NaN, double.PositiveInfinity), wide.GetConfidenceInterval());
        wide = TTest.OneSample([-4 * unit, -5 * unit], 0.0);
        Assert.Equal((double.NegativeInfinity, double.NaN), wide.GetConfidenceInterval());

        // At this level the only finite end is 3.0, which lies below the estimate and would fit.
        wide = TTest.OneSample([4 * unit, 5 * unit], 0.0, AlternativeHypothesis.Less);
        Assert.Equal((double.NegativeInfinity, double.NaN), wide.GetConfidenceInterval(0.1));

        // The difference of the means is 1.05 times the largest double, and the p-value is above 0.05.
        const double Max = double.MaxValue;
        var difference = TTest.TwoSample([Max, 0.5 * Max], [-0.5 * Max, -0.1 * Max]);
        Assert.Equal(double.PositiveInfinity, difference.Estimate);
        Assert.InRange(difference.PValue, 0.05, 0.1);
        Assert.Equal((double.NaN, double.PositiveInfinity), difference.GetConfidenceInterval());

        // These lie so close together that no end of the interval can fit.
        var h = BigInteger.One << 1100;
        Assert.Equal(
            (double.PositiveInfinity, double.PositiveInfinity),
            TTest.OneSample([h, h + 1, h + 3], 0.0).GetConfidenceInterval());
        Assert.Equal(
            (double.NegativeInfinity, double.NegativeInfinity),
            TTest.OneSample([-h, -h - 1, -h - 3], 0.0).GetConfidenceInterval());
    }

    [Fact]
    public void MissingAndInfiniteValues_GiveNaN()
    {
        NaInt<int>[] missing = [1, NaInt<int>.Na, 3];
        AssertNaN(TTest.OneSample(missing, 1.0));

        // A whole number can be too large for a double.
        BigInteger[] beyond = [BigInteger.Pow(10, 400), 1, 2, 3, 4];
        AssertNaN(TTest.OneSample(beyond, 1.0));
        AssertNaN(TTest.TwoSample(beyond, s_sample));
        AssertNaN(TTest.Paired(s_sample, beyond));

        // Its differences from itself are zero, as they are for any finite sample.
        var same = TTest.Paired(beyond, beyond);
        Assert.Equal((double.NaN, double.NaN), (same.Statistic, same.PValue));
        Assert.Equal((0.0, 0.0), (same.Estimate, same.StandardError));

        // These differences are too large as well.
        BigInteger[] small = [1, 2, 3, 4, 5];
        AssertNaN(TTest.Paired(beyond, small));
        AssertNaN(TTest.Paired(beyond, Array.ConvertAll(beyond, v => -v)));
        AssertNaN(TTest.Paired(small, beyond));
        Assert.Equal(double.NaN, TTest.Paired(small, beyond).Estimate);

        // Subtracting two missing or infinite values in their own type must not hide them.
        NaInt<Int128>[] missingLong = [Int128.One << 120, NaInt<Int128>.Na, (Int128.One << 120) + 1];
        AssertNaN(TTest.Paired(missingLong, missingLong));
        AssertNaN(TTest.TwoSample(missingLong, missingLong));
        Decimal128[] infinite = [1, Decimal128.PositiveInfinity, 3];
        AssertNaN(TTest.Paired(infinite, infinite));
        AssertNaN(TTest.TwoSample(infinite, infinite));

        // The interval of the mean does not depend on the one tested.
        var untested = TTest.OneSample(s_sample, double.NaN);
        Assert.Equal(double.NaN, untested.PValue);
        Assert.Equal(TTest.OneSample(s_sample, 0.0).GetConfidenceInterval(), untested.GetConfidenceInterval());

        foreach (var value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            double[] sample = [1.0, value, 3.0, 4.0, 6.0];

            AssertNaN(TTest.OneSample(sample, 1.0));
            AssertNaN(TTest.OneSample(sample, 1.0, AlternativeHypothesis.Greater));
            AssertNaN(TTest.OneSample(sample, 1.0, AlternativeHypothesis.Less));
            AssertNaN(TTest.Paired(sample, s_sample));
            AssertNaN(TTest.Paired(s_sample, sample));

            foreach (var equalVariances in new[] { false, true })
            {
                AssertNaN(TTest.TwoSample(sample, s_sample, equalVariances: equalVariances));
                AssertNaN(TTest.TwoSample(s_sample, sample, equalVariances: equalVariances));
                AssertNaN(TTest.TwoSample(sample, sample, equalVariances: equalVariances));

                // The spread of the other sample must not overflow.
                AssertNaN(TTest.TwoSample(
                    sample, [double.MaxValue, double.MinValue], equalVariances: equalVariances));
                AssertNaN(TTest.TwoSample(sample, [1e-200, 3e-200], equalVariances: equalVariances));
            }
        }

        static void AssertNaN(TTestResult result)
        {
            Assert.Equal(double.NaN, result.Statistic);
            Assert.Equal(double.NaN, result.PValue);
            Assert.Equal(double.NaN, result.StandardError);
            Assert.Equal((double.NaN, double.NaN), result.GetConfidenceInterval());
        }
    }

    [Fact]
    public void SamplesWithoutSpread_GiveAnInfiniteStatistic()
    {
        // Their mean can round, so check sizes where dividing the sum by the count does not give the value back.
        for (var count = 2; count < 200; count++)
        {
            var x = Enumerable.Repeat(0.1, count).ToArray();
            var same = Enumerable.Repeat(0.1, count + 1).ToArray();
            var larger = Enumerable.Repeat(0.3, count).ToArray();

            Check(TTest.OneSample(x, 0.1), double.NaN, double.NaN);
            Check(TTest.OneSample(x, 0.3), double.NegativeInfinity, 0.0);
            Check(TTest.OneSample(x, 0.3, AlternativeHypothesis.Greater), double.NegativeInfinity, 1.0);
            Check(TTest.OneSample(x, 0.3, AlternativeHypothesis.Less), double.NegativeInfinity, 0.0);
            Check(TTest.Paired(x, x), double.NaN, double.NaN);
            Check(TTest.Paired(larger, x), double.PositiveInfinity, 0.0);

            foreach (var equalVariances in new[] { false, true })
            {
                Check(
                    TTest.TwoSample(x, same, equalVariances: equalVariances), double.NaN, double.NaN);
                Check(
                    TTest.TwoSample(larger, x, equalVariances: equalVariances),
                    double.PositiveInfinity,
                    0.0);
            }

            // A third to 28 digits differs from the nearest double, and large neighboring integers share one.
            var thirds = Enumerable.Repeat(1m / 3m, count).ToArray();
            var moreThirds = Enumerable.Repeat(1m / 3m, count + 1).ToArray();
            var whole = Enumerable.Repeat(long.MaxValue - 1, count).ToArray();
            var next = Enumerable.Repeat(long.MaxValue, count + 1).ToArray();

            Check(TTest.OneSample(thirds, 1.0 / 3.0), double.NaN, double.NaN);
            Check(TTest.TwoSample(thirds, moreThirds), double.NaN, double.NaN);
            Check(TTest.OneSample(whole, long.MaxValue), double.NaN, double.NaN);
            Check(TTest.TwoSample(next, whole), double.PositiveInfinity, 0.0);
            Check(TTest.Paired(whole, next.AsSpan(1)), double.NegativeInfinity, 0.0);
        }

        static void Check(TTestResult result, double statistic, double probability)
        {
            Assert.Equal(statistic, result.Statistic);
            Assert.Equal(probability, result.PValue);
            Assert.Equal(0.0, result.StandardError);

            if (result.Alternative == AlternativeHypothesis.TwoSided)
            {
                Assert.Equal((result.Estimate, result.Estimate), result.GetConfidenceInterval());
            }
        }
    }

    [Fact]
    public void EqualVariances_AllowASingleValue()
    {
        double[] single = [12.0];

        // The spread comes from the larger sample alone.
        var result = TTest.TwoSample(single, s_sample, equalVariances: true);
        var error = Stats.StandardDeviation<double>(s_sample) * Math.Sqrt(1.2);

        Assert.Equal(4.0, result.DegreesOfFreedom);
        Assert.Equal(error, result.StandardError, 1e-14);
        Assert.Equal(5.6 / error, result.Statistic, 1e-14);
    }

    [Fact]
    public void TTests_RejectSamplesThatAreTooSmall()
    {
        double[] single = [1.0];

        Assert.Throws<NumericsArgumentException>(() => TTest.OneSample(single, 0.0));
        Assert.Throws<NumericsArgumentException>(() => TTest.OneSample<double>([], 0.0));
        Assert.Throws<NumericsArgumentException>(() => TTest.Paired(single, single));
        Assert.Throws<NumericsArgumentException>(() => TTest.Paired(single, s_sample));
        Assert.Throws<NumericsArgumentException>(() => TTest.TwoSample(single, s_sample));
        Assert.Throws<NumericsArgumentException>(() => TTest.TwoSample(s_sample, single));
        Assert.Throws<NumericsArgumentException>(
            () => TTest.TwoSample(single, single, equalVariances: true));
        Assert.Throws<NumericsArgumentException>(
            () => TTest.TwoSample<double, double>([], s_sample, equalVariances: true));
        Assert.Throws<NumericsArgumentException>(
            () => TTest.TwoSample<double, double>(s_sample, [], equalVariances: true));
    }

    [Fact]
    public void TensorTests_CheckArgumentsBeforeCopyingTheSamples()
    {
        // One stored value represents more observations than any array can hold.
        static ReadOnlyTensorSpan<double> Sample() => new((double[])[1], [int.MaxValue], [0]);
        static ReadOnlyTensorSpan<double> Single() => new((double[])[1], [1]);
        const AlternativeHypothesis Unknown = (AlternativeHypothesis)99;

        Assert.Throws<ArgumentOutOfRangeException>("alternative", () => TTest.OneSample(Sample(), 0, Unknown));
        Assert.Throws<ArgumentOutOfRangeException>("alternative", () => TTest.Paired(Sample(), Sample(), 0, Unknown));
        Assert.Throws<ArgumentOutOfRangeException>("alternative", () => TTest.TwoSample(Sample(), Sample(), 0, Unknown));
        Assert.Throws<NumericsArgumentException>(() => TTest.TwoSample(Sample(), Single()));
        Assert.Throws<ArgumentOutOfRangeException>("alternative", () => LinearRegression.Fit(Sample(), Sample(), Unknown));
    }

    [Fact]
    public void TTests_RejectOtherArguments()
    {
        const AlternativeHypothesis Unknown = (AlternativeHypothesis)3;
        var series = Series.Create(s_sample);

        Assert.Throws<ArgumentOutOfRangeException>(() => TTest.OneSample(s_sample, 0.0, Unknown));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => TTest.Paired(s_sample, s_sample, 0.0, Unknown));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => TTest.TwoSample(s_sample, s_sample, 0.0, Unknown));

        Assert.Throws<ArgumentNullException>(() => TTest.OneSample((IReadOnlySeries<double>)null!, 0.0));
        Assert.Throws<ArgumentNullException>(() => TTest.Paired((IReadOnlySeries<double>)null!, series));
        Assert.Throws<ArgumentNullException>(() => TTest.Paired(series, (IReadOnlySeries<double>)null!));
        Assert.Throws<ArgumentNullException>(() => TTest.TwoSample((IReadOnlySeries<double>)null!, series));
        Assert.Throws<ArgumentNullException>(() => TTest.TwoSample(series, (IReadOnlySeries<double>)null!));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(1.0)]
    [InlineData(-0.5)]
    [InlineData(95.0)]
    [InlineData(double.NaN)]
    public void ConfidenceInterval_OfALevelThatIsNotBetweenZeroAndOne_IsRejected(double level)
    {
        var result = TTest.OneSample(s_sample, 0.0);
        Action[] intervals =
        [
            () => result.GetConfidenceInterval(level),
            () => Bootstrap.ConfidenceInterval(s_sample, Stats.Mean, 2, new Philox(1), level),
            () => Bootstrap.ConfidenceIntervalFromReplicates(1.0, s_sample, level),
        ];

        foreach (var interval in intervals)
        {
            var exception = Assert.Throws<ArgumentOutOfRangeException>(nameof(level), interval);
            Assert.Equal<object>(level, exception.ActualValue);
        }
    }

    [Fact]
    public void Independence_OfATransposedTable_IsTheSame()
    {
        var table = new NumericMatrix<int>([10, 4, 7, 3, 9, 12], 2, 3);
        var transposed = new NumericMatrix<int>([10, 3, 4, 9, 7, 12], 3, 2);
        var result = ChiSquaredTest.Independence(table);

        Assert.Equal(result.Statistic, ChiSquaredTest.Independence(transposed).Statistic, 1e-14);
        Assert.Equal(result.DegreesOfFreedom, ChiSquaredTest.Independence(transposed).DegreesOfFreedom);

        // The correction is for two rows and two columns only.
        Assert.Equal(result, ChiSquaredTest.Independence(table, continuityCorrection: false));
    }

    [Fact]
    public void GoodnessOfFit_EqualCountsGiveAnExactFitEvenWhenTheirSumRounds()
    {
        var result = ChiSquaredTest.GoodnessOfFit(Enumerable.Repeat(1e40, 7).ToArray());
        Assert.Equal((0.0, 1.0, 1e40), (result.Statistic, result.PValue, result.SmallestExpectedCount));
    }

    [Fact]
    public void GoodnessOfFit_KeepsTheDifferencesBetweenLargeCounts()
    {
        // Each count differs from the expectation by one. Both round to that expectation as doubles.
        const long Expected = 1L << 60;
        long[] observed = [Expected - 1, Expected + 1];
        Assert.Equal(2.0 / Expected, ChiSquaredTest.GoodnessOfFit(observed).Statistic);
        Assert.Equal(2.0 / Expected, ChiSquaredTest.GoodnessOfFit(observed, [Expected, Expected]).Statistic);
    }

    [Fact]
    public void GoodnessOfFit_CanHaveAFiniteStatisticWhenTheRatioOverflows()
    {
        var count = Math.ScaleB(1, -40);
        // The first ratio is about 2^1034 but the contribution is only 2^994.
        var result = ChiSquaredTest.GoodnessOfFit([count, 1.0], [double.Epsilon, 1.0]);
        Assert.Equal(Math.ScaleB(1, 994), result.Statistic);
    }

    [Fact]
    public void GoodnessOfFit_KeepsUnitDifferencesAtTheIntegerLimits()
    {
        long[] counts = [long.MaxValue, long.MaxValue - 2];
        double[] expected = [Math.ScaleB(1, 63), Math.ScaleB(1, 63)];
        Assert.Equal(Math.ScaleB(10, -63), ChiSquaredTest.GoodnessOfFit(counts, expected).Statistic);
        ulong[] unsigned = [ulong.MaxValue, ulong.MaxValue - 2];
        Assert.Equal(Math.ScaleB(10, -64), ChiSquaredTest.GoodnessOfFit(unsigned,
            [Math.ScaleB(1, 64), Math.ScaleB(1, 64)]).Statistic);

        // Neither the sum of squares nor the square of the sum fits in 64 bits.
        var near = Enumerable.Repeat(int.MaxValue, 32).ToArray();
        near[^1]--;
        Assert.Equal(31.0 / (32L * int.MaxValue - 1), ChiSquaredTest.GoodnessOfFit(near).Statistic);
    }

    [Fact]
    public void GoodnessOfFit_RoundsOnceWhenLargeCountsDifferByOne()
    {
        // The numerator 3 Σx² − (Σx)² is exactly 2 in each case. The few units in the
        // denominator beyond the precision of a double do not change the rounded ratio.
        const long Count = 1L << 60;
        Assert.Equal(Math.ScaleB(2.0 / 3, -60), ChiSquaredTest.GoodnessOfFit([Count + 1, Count, Count]).Statistic);
        const ulong High = ulong.MaxValue;
        Assert.Equal(Math.ScaleB(2.0 / 3, -64), ChiSquaredTest.GoodnessOfFit([High, High - 1, High - 1]).Statistic);
    }

    [Fact]
    public void GoodnessOfFit_AccumulatesSquaresBeyond128Bits()
    {
        // Half the counts are zero and half are twice the mean, so each contributes the mean.
        var counts = new ulong[128];
        Array.Fill(counts, ulong.MaxValue, 0, 64);
        var fit = ChiSquaredTest.GoodnessOfFit(counts);
        Assert.Equal(Math.ScaleB(1, 70), fit.Statistic);
        Assert.Equal(Math.ScaleB(1, 63), fit.SmallestExpectedCount);
        Assert.True(double.IsNaN(ChiSquaredTest.GoodnessOfFit([0UL, 0UL]).Statistic));
        Assert.Throws<NumericsArgumentException>(() => ChiSquaredTest.GoodnessOfFit([long.MaxValue, -1L]));
    }

    [Fact]
    public void GoodnessOfFit_LargeIntegerDifferencesNeedNoPerCountAllocation()
    {
        var observed = Enumerable.Repeat((1L << 60) + 1, 512).ToArray();
        var expected = Enumerable.Repeat(Math.ScaleB(1, 60), observed.Length).ToArray();
        var few = AllocationCounter.Allocated(() =>
            ChiSquaredTest.GoodnessOfFit<long>(observed.AsSpan(0, 2), expected.AsSpan(0, 2)));
        var many = AllocationCounter.Allocated(() => ChiSquaredTest.GoodnessOfFit(observed, expected));
        Assert.Equal(few, many);

        // The nearest double to ulong.MaxValue is one greater.
        var unsigned = Enumerable.Repeat(ulong.MaxValue, observed.Length).ToArray();
        Array.Fill(expected, Math.ScaleB(1, 64));
        Assert.Equal(few, AllocationCounter.Allocated(() => ChiSquaredTest.GoodnessOfFit(unsigned, expected)));
    }

    [Theory]
    [InlineData(-600)]
    [InlineData(60)]
    public void Independence_ScalingWholeCountsOnlyScalesTheStatistic(int exponent)
    {
        double[] cells = [2, 3, 5, 7, 11, 13];
        var scaled = new NumericMatrix<double>(Array.ConvertAll(cells, x => Math.ScaleB(x, exponent)), 2, 3);
        var result = ChiSquaredTest.Independence(scaled);
        // Form each exact integer numerator and denominator before the one division.
        var expected = 0.0;
        for (var i = 0; i < cells.Length; i++)
        {
            var product = (i < 3 ? 10 : 31) * (cells[i % 3] + cells[3 + i % 3]);
            var difference = cells[i] * 41 - product;
            expected += difference * difference / (41 * product);
        }

        Assert.Equal(Math.ScaleB(expected, exponent), result.Statistic);
        Assert.Equal(Math.ScaleB(90.0 / 41, exponent), result.SmallestExpectedCount);
        var ordinary = new NumericMatrix<double>(cells, 2, 3);
        Assert.Equal(AllocationCounter.Allocated(() => ChiSquaredTest.Independence(ordinary)),
            AllocationCounter.Allocated(() => ChiSquaredTest.Independence(scaled)));
    }

    [Fact]
    public void Independence_EqualCountsGiveAnExactFitEvenWhenTheirSumRounds()
    {
        var table = new NumericMatrix<double>(Enumerable.Repeat(1e40, 8).ToArray(), 2, 4);
        var result = ChiSquaredTest.Independence(table);
        Assert.Equal((0.0, 1.0, 1e40), (result.Statistic, result.PValue, result.SmallestExpectedCount));
    }

    [Theory]
    [InlineData(false, 4.0)]
    [InlineData(true, 1.0)]
    public void Independence_KeepsTheDifferencesBetweenLargeCounts(bool corrected, double sumOfSquares)
    {
        const long Expected = 1L << 60;
        var table = new NumericMatrix<long>([Expected - 1, Expected + 1, Expected + 1, Expected - 1], 2, 2);
        var result = ChiSquaredTest.Independence(table, corrected);
        Assert.Equal(sumOfSquares / Expected, result.Statistic);
    }

    [Fact]
    public void Independence_RoundsLargeIntegerContributionsOnEitherSideOfATie()
    {
        // Each contribution is 100000001² / mean. Its numerator is exactly halfway between two doubles.
        const long Mean = 1L << 60;
        const double Lower = 10_000_000_200_000_000;
        Assert.Equal(Math.ScaleB(Lower + 2, -58), Statistic(Mean - 1));
        Assert.Equal(Math.ScaleB(Lower, -58), Statistic(Mean));
        Assert.Equal(Math.ScaleB(Lower, -58), Statistic(Mean + 1));

        static double Statistic(long mean)
        {
            var low = mean - 100_000_001;
            var high = mean + 100_000_001;
            var table = new NumericMatrix<long>([low, high, high, low], 2, 2);
            return ChiSquaredTest.Independence(table, continuityCorrection: false).Statistic;
        }
    }

    [Fact]
    public void Independence_RoundsTheSmallestExpectedCountAtATie()
    {
        const long Mean = (1L << 60) + 384;
        var table = new NumericMatrix<long>([Mean, Mean, Mean, Mean], 2, 2);
        // The two nearest doubles are 256 apart and the upper one has an even significand.
        Assert.Equal((double)((1L << 60) + 512), ChiSquaredTest.Independence(table).SmallestExpectedCount);
    }

    [Fact]
    public void Independence_LargeStridedCountsMatchTheExactTable()
    {
        const int Size = 65;
        var padded = new long[Size * Size * 2];
        var whole = new BigInteger[Size * Size];
        for (var i = 0; i < whole.Length; i++)
        {
            whole[i] = padded[2 * i] = (1L << 60) + 8 + (i % 31);
            padded[(2 * i) + 1] = -1;
        }

        var expected = ChiSquaredTest.Independence(new NumericMatrix<BigInteger>(whole, Size, Size));
        var actual = ChiSquaredTest.Independence(padded.AsReadOnlyTensorSpan([Size, Size], [2 * Size, 2]));
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Independence_LargeCountsNeedStorageOnlyForTheMargins()
    {
        // The shapes have the same total number of margins. Each row and column averages 2^60.
        var square = MakeTable(32, 32);
        var narrow = MakeTable(2, 62);
        Assert.Equal(Math.ScaleB(1024, -60), ChiSquaredTest.Independence(square).Statistic);
        Assert.Equal(AllocationCounter.Allocated(() => ChiSquaredTest.Independence(narrow)),
            AllocationCounter.Allocated(() => ChiSquaredTest.Independence(square)));

        static NumericMatrix<long> MakeTable(int rows, int columns)
        {
            var counts = Enumerable.Range(0, rows * columns)
                .Select(i => (1L << 60) + ((i + (i / columns)) % 2 == 0 ? 1 : -1)).ToArray();
            return new NumericMatrix<long>(counts, rows, columns);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Independence_LargeCountsMatchWholeNumberArithmetic(bool corrected)
    {
        const ulong High = ulong.MaxValue;
        Check([High, High - 1, High - 2, High - 4], 2);
        Check([High, 0, 1, High - 2], 2);
        Check([High, 3, 7, 0], 2);
        Check([High, High, 0, 0], 2);
        Check([High, 0, High, 0], 2);
        Check([High, High >> 1, High / 3, 3, 0, 1, High - 7, High, High - 2], 3);
        Check([High, High - 1, High - 2, High - 1, High - 2, High - 3], 3);

        void Check(ulong[] cells, int columns)
        {
            var rows = cells.Length / columns;
            var wide = new NumericMatrix<BigInteger>(Array.ConvertAll(cells, x => (BigInteger)x), rows, columns);
            var table = new NumericMatrix<ulong>(cells, rows, columns);
            Assert.Equal(ChiSquaredTest.Independence(wide, corrected), ChiSquaredTest.Independence(table, corrected));
        }
    }

    [Fact]
    public void Independence_ValidatesCountsAfterTheTotalExceedsDoublePrecision()
    {
        var table = new NumericMatrix<long>([long.MaxValue, 1, 1, -1], 2, 2);
        Assert.Throws<NumericsArgumentException>(() => ChiSquaredTest.Independence(table));
    }

    [Theory]
    [InlineData(false, 9.0)]
    [InlineData(true, 4.0)]
    public void Independence_AppliesTheCorrectionInTheOriginalUnits(bool corrected, double sumOfSquares)
    {
        // The deviations have size 1.5, or 1.0 after correction.
        const long Expected = 1L << 60;
        const decimal Low = Expected - 1.5m;
        const decimal High = Expected + 1.5m;
        var table = new NumericMatrix<decimal>([High, Low, Low, High], 2, 2);
        var result = ChiSquaredTest.Independence(table, corrected);
        Assert.Equal(Expected, result.SmallestExpectedCount);
        Assert.Equal(sumOfSquares / Expected, result.Statistic);
    }

    [Fact]
    public void Independence_KeepsContributionsFromExpectedCountsThatRoundToZero()
    {
        // A diagonal table has chi-squared equal to its total. The first cell has expectation about 1e-400.
        var table = new NumericMatrix<double>([1e-200, 0, 0, 1], 2, 2);
        var result = ChiSquaredTest.Independence(table, continuityCorrection: false);
        Assert.Equal(0.0, result.SmallestExpectedCount);
        Assert.Equal(1.0, result.Statistic);
    }

    [Fact]
    public void ChiSquaredTests_OfCountsWhoseTotalsOverflow_GiveTheirResults()
    {
        double[] large = [1e308, 1e308];
        CheckExactFit(ChiSquaredTest.GoodnessOfFit(large), 1e308);
        CheckExactFit(ChiSquaredTest.GoodnessOfFit(large, large), 1e308);
        Assert.Throws<NumericsArgumentException>(() => ChiSquaredTest.GoodnessOfFit(large, [1.5e308, 1.5e308]));

        foreach (var isCorrected in new[] { true, false })
        {
            foreach (var count in new[] { 1e200, 1e308, 1e-200 })
            {
                CheckExactFit(Independence(isCorrected, count, count, count, count), count);
            }

            // A row far smaller than the other still has its expected counts.
            CheckExactFit(Independence(isCorrected, 1e-150, 1e-150, 1e200, 1e200), 1e-150);
        }

        // A statistic grows with the counts. The correction is too small to matter in the first of these, and
        // brings every count to the expected one in the second.
        var ordinary = ChiSquaredTest.Independence(new NumericMatrix<double>([3.0, 1.0, 1.0, 3.0], 2, 2), false);
        var factor = double.ScaleB(1.0, 600);
        var scaled = Independence(true, 3.0 * factor, factor, factor, 3.0 * factor);
        Assert.Equal(ordinary.Statistic * factor, scaled.Statistic);
        Assert.Equal(2.0 * factor, scaled.SmallestExpectedCount);
        Assert.Equal(0.0, Independence(true, 3.0 / factor, 1.0 / factor, 1.0 / factor, 3.0 / factor).Statistic);

        static void CheckExactFit(ChiSquaredTestResult result, double expected)
        {
            Assert.Equal(0.0, result.Statistic);
            Assert.Equal(1.0, result.PValue);
            Assert.Equal(expected, result.SmallestExpectedCount, 1e-14 * expected);
        }

        static ChiSquaredTestResult Independence(bool isCorrected, params double[] cells)
        {
            return ChiSquaredTest.Independence(new NumericMatrix<double>(cells, 2, 2), isCorrected);
        }
    }

    [Fact]
    public void ChiSquaredTests_OfCountsThatAreMissingOrAllZero_GiveNaN()
    {
        double[] counts = [double.NaN, 4.0, 5.0];
        double[] expected = [3.0, 3.0, 3.0];
        NaInt<int>[] missing = [1, NaInt<int>.Na, 3];
        int[] zeros = [0, 0, 0];

        AssertNaN(ChiSquaredTest.GoodnessOfFit(counts));
        AssertNaN(ChiSquaredTest.GoodnessOfFit(counts, expected));
        AssertNaN(ChiSquaredTest.GoodnessOfFit(expected, counts));
        AssertNaN(ChiSquaredTest.GoodnessOfFit(missing));
        AssertNaN(ChiSquaredTest.GoodnessOfFit(zeros));

        foreach (var isCorrected in new[] { true, false })
        {
            AssertNaN(Independence(isCorrected, double.NaN, 1.0, 2.0, 3.0));
            AssertNaN(Independence(isCorrected, double.PositiveInfinity, 1.0, 2.0, 3.0));
            AssertNaN(Independence(isCorrected, 0.0, 0.0, 2.0, 3.0));
            AssertNaN(Independence(isCorrected, 0.0, 1.0, 0.0, 3.0));
            AssertNaN(Independence(isCorrected, 0.0, 0.0, 0.0, 0.0));
        }

        static ChiSquaredTestResult Independence(bool isCorrected, params double[] cells)
        {
            return ChiSquaredTest.Independence(new NumericMatrix<double>(cells, 2, 2), isCorrected);
        }

        static void AssertNaN(ChiSquaredTestResult result)
        {
            Assert.Equal(double.NaN, result.Statistic);
            Assert.Equal(double.NaN, result.PValue);
        }
    }

    [Fact]
    public void GoodnessOfFit_WithAnImpossibleCategory_IsInfiniteOnlyIfItWasObserved()
    {
        foreach (double zero in new[] { 0.0, -0.0 })
        {
            double[] expected = [zero, 5.0, 5.0];

            var observed = ChiSquaredTest.GoodnessOfFit([1, 4, 5], expected);
            Assert.Equal(double.PositiveInfinity, observed.Statistic);
            Assert.Equal(0.0, observed.PValue);

            Assert.Equal(double.NaN, ChiSquaredTest.GoodnessOfFit([0, 5, 5], expected).Statistic);
        }
    }

    [Fact]
    public void ChiSquaredTests_RejectOtherArguments()
    {
        double[] expected = [5.0, 5.0, 5.0];
        var series = Series.Create(expected);

        Assert.Throws<NumericsArgumentException>(() => ChiSquaredTest.GoodnessOfFit<int>([]));
        Assert.Throws<NumericsArgumentException>(() => ChiSquaredTest.GoodnessOfFit([5]));
        Assert.Throws<NumericsArgumentException>(() => ChiSquaredTest.GoodnessOfFit([5, -1]));
        Assert.Throws<NumericsArgumentException>(() => ChiSquaredTest.GoodnessOfFit([5, 10], expected));
        Assert.Throws<NumericsArgumentException>(() => ChiSquaredTest.GoodnessOfFit([5, 11, -1], expected));
        Assert.Throws<NumericsArgumentException>(
            () => ChiSquaredTest.GoodnessOfFit([5, 5, 5], [20.0, -10.0, 5.0]));
        Assert.Throws<NumericsArgumentException>(() => ChiSquaredTest.GoodnessOfFit([5, 5, 6], expected));
        Assert.Throws<NumericsArgumentException>(() => ChiSquaredTest.GoodnessOfFit([5, 5, 5], expected, 2));
        Assert.Throws<NumericsArgumentException>(
            () => ChiSquaredTest.GoodnessOfFit([5, 5, 5], expected, int.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ChiSquaredTest.GoodnessOfFit([5, 5, 5], expected, -1));
        Assert.Equal(1, ChiSquaredTest.GoodnessOfFit([5, 5, 5], expected, 1).DegreesOfFreedom);

        Assert.Throws<ArgumentNullException>(() => ChiSquaredTest.GoodnessOfFit((IReadOnlySeries<int>)null!));
        Assert.Throws<ArgumentNullException>(
            () => ChiSquaredTest.GoodnessOfFit((IReadOnlySeries<int>)null!, series));
        Assert.Throws<ArgumentNullException>(() => ChiSquaredTest.GoodnessOfFit(series, null!));

        Assert.Throws<NumericsArgumentException>(
            () => ChiSquaredTest.Independence(new NumericMatrix<int>([1, 2, 3], 1, 3)));
        Assert.Throws<NumericsArgumentException>(
            () => ChiSquaredTest.Independence(new NumericMatrix<int>([1, 2, 3], 3, 1)));
        Assert.Throws<NumericsArgumentException>(
            () => ChiSquaredTest.Independence(new NumericMatrix<int>([1, 2, 3, -4], 2, 2)));
        Assert.Throws<NumericsArgumentException>(() => ChiSquaredTest.Independence(default(NumericMatrix<int>)));
    }
}
