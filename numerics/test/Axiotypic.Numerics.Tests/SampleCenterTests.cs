// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Statistics;

namespace Axiotypic.Numerics;

/// <summary>
/// Checks samples whose values are finite in their own type and too large for the result type. A statistic that depends
/// only on the distances between the values must not depend on how far from zero they lie.
/// </summary>
public sealed class SampleCenterTests
{
    private static readonly int[] s_offsets = [3, 0, 10, 4, 25];

    public static TheoryData<string> Origins => ["positive", "negative", "at the largest double"];

    [Fact]
    public void NeighboringIntegers_BeyondTheRangeOfADouble_HaveAPerfectCorrelation()
    {
        var h = BigInteger.One << 1100;
        BigInteger[] x = [h, h + 1, h + 2, h + 3];
        int[] y = [0, 1, 2, 3];

        Assert.Equal(1.0, Stats.PearsonCorrelation<BigInteger, int, double>(x, y));
        Assert.Equal(0.0, Stats.Skewness<BigInteger, double>(x));
        Assert.Equal(5.0 / 3.0, Stats.Variance<BigInteger, double>(x));
    }

    [Theory]
    [MemberData(nameof(Origins))]
    public void Offsets_AreMeasuredFromTheValueNearestZero(string position)
    {
        var origin = GetOrigin(position);
        var sample = Array.ConvertAll(s_offsets, v => origin + (origin.Sign * v));
        var center = new SampleCenter<BigInteger, double>(sample);

        Assert.Equal(origin, center.Origin);
        Assert.False(center.IsConstant);
        Assert.Equal(
            s_offsets.Select(v => (double)(origin.Sign * v)),
            sample.Select(v => Math.ScaleB(center.GetValue(v), center.Exponent)));
        Assert.Equal(origin.Sign * 8.4, Math.ScaleB(center.MeanOffset, center.Exponent), 1e-14);
    }

    [Theory]
    [MemberData(nameof(Origins))]
    public void FixedPointAtZero_SubtractsNoOrigin(string position)
    {
        var origin = GetOrigin(position);
        var sample = Array.ConvertAll(s_offsets, v => origin + (origin.Sign * v));
        var center = new SampleCenter<BigInteger, double>(sample, aboutZero: true);

        Assert.Equal(BigInteger.Zero, center.Origin);
        Assert.Equal(0.0, center.MeanOffset);
        Assert.Equal(origin.Sign * double.PositiveInfinity, center.GetValue(sample[^1]));
    }

    [Fact]
    public void NarrowResultTypes_KeepTheDistancesOfWiderValues()
    {
        AssertOffsets<double, Half>(1e6);
        AssertOffsets<double, Half>(-1e6);
        AssertOffsets<int, Half>(int.MaxValue - 25);
        AssertOffsets<int, Half>(int.MinValue + 25);
        AssertOffsets<ulong, Half>(ulong.MaxValue - 25);
        AssertOffsets<decimal, Half>(-1_000_000.25m);
        AssertOffsets<double, float>(Math.ScaleB(1.0, 140), Math.ScaleB(1.0, 100));
        AssertOffsets<double, Decimal32>(Math.ScaleB(1.0, 325), Math.ScaleB(1.0, 290), 1e-6);

        static void AssertOffsets<T, TResult>(T origin, double unit = 1.0, double tolerance = 0.0)
            where T : struct, INumber<T>
            where TResult : struct, IFloatingPointIeee754<TResult>
        {
            var isNegative = T.IsNegative(origin);
            var steps = Array.ConvertAll(s_offsets, v => T.CreateChecked(v) * T.CreateChecked(unit));
            var sample = Array.ConvertAll(steps, v => isNegative ? origin - v : origin + v);
            Assert.True(TResult.IsInfinity(TResult.CreateChecked(sample[0])));

            var center = new SampleCenter<T, TResult>(sample);
            Assert.Equal(origin, center.Origin);

            for (var i = 0; i < sample.Length; i++)
            {
                var offset = double.CreateChecked(TResult.ScaleB(center.GetValue(sample[i]), center.Exponent));
                var expected = (isNegative ? -s_offsets[i] : s_offsets[i]) * unit;
                Assert.Equal(expected, offset, tolerance * Math.Abs(expected));
            }
        }
    }

    [Fact]
    public void ValuesOnBothSidesOfZero_AreNotSubtracted()
    {
        // In int, the difference between the two ends wraps to one.
        var signed = new SampleCenter<int, Half>([int.MinValue, int.MaxValue]);
        Assert.Equal(0, signed.Origin);
        Assert.False(Half.IsFinite(signed.MeanOffset));

        var h = BigInteger.One << 1100;
        AssertUndefined([h, h + 1, -h, 3 - h]);
        AssertUndefined([h, h + 1, h + 3, 0]);
    }

    [Fact]
    public void RangeBeyondADouble_GivesNaN()
    {
        var h = BigInteger.One << 1100;
        AssertUndefined([h, 2 * h, 3 * h, 5 * h]);
        AssertUndefined([-h, -2 * h, -3 * h, -5 * h]);
    }

    [Fact]
    public void EqualValues_BeyondTheRangeOfADouble_AreConstant()
    {
        var h = BigInteger.One << 1100;
        BigInteger[] sample = [h, h, h, h];
        BigInteger[] other = [1, 2, 4, 3];

        Assert.True(new SampleCenter<BigInteger, double>(sample).IsConstant);
        Assert.Equal(0.0, Stats.Variance<BigInteger, double>(sample));
        Assert.Equal(double.NaN, Stats.Skewness<BigInteger, double>(sample));
        Assert.Equal(double.NaN, Stats.Kurtosis<BigInteger, double>(sample));
        Assert.Equal(double.NaN, Stats.PearsonCorrelation<BigInteger, BigInteger, double>(sample, other));
        Assert.Equal(double.NaN, Stats.PearsonCorrelation<BigInteger, BigInteger, double>(other, sample));
    }

    [Fact]
    public void GenuineInfinities_GiveNaN()
    {
        // Decimal128 has finite values beyond a double, and infinities too.
        var far = Decimal128.Parse("1e400", System.Globalization.CultureInfo.InvariantCulture);
        AssertUndefined([far, far, far, Decimal128.PositiveInfinity]);
        AssertUndefined([-far, -far, -far, Decimal128.NegativeInfinity]);
        AssertUndefined([far, far, far, Decimal128.NaN]);

        AssertAllOneInfinity(double.PositiveInfinity);
        AssertAllOneInfinity(double.NegativeInfinity);
        AssertAllOneInfinity(Decimal128.PositiveInfinity);
        AssertAllOneInfinity(Decimal128.NegativeInfinity);

        static void AssertAllOneInfinity<T>(T infinity)
            where T : struct, INumber<T>
        {
            T[] sample = [infinity, infinity, infinity, infinity];
            Assert.Equal(T.Zero, new SampleCenter<T, double>(sample).Origin);
            AssertUndefined(sample);
        }
    }

    [Fact]
    public void Decimals_BeyondTheRangeOfADouble_KeepTheirStatistics()
    {
        // The unit is 1e306, so the offsets fit in a double and the values do not.
        int[] y = [0, 1, 3, 2, 7];
        AssertShape<Decimal128>();
        AssertShape<Decimal64>();

        void AssertShape<T>()
            where T : struct, INumber<T>
        {
            var sample = Array.ConvertAll(s_offsets, v => T.CreateChecked(1000 + v) * T.CreateChecked(1e306));
            Assert.Equal(double.PositiveInfinity, double.CreateChecked(sample[0]));
            Assert.Equal(
                Stats.PearsonCorrelation<int, int, double>(s_offsets, y),
                Stats.PearsonCorrelation<T, int, double>(sample, y),
                1e-15);
            Assert.Equal(
                Stats.Skewness<int, double>(s_offsets), Stats.Skewness<T, double>(sample), 1e-14);
            Assert.Equal(
                Stats.Kurtosis<int, double>(s_offsets), Stats.Kurtosis<T, double>(sample), 1e-14);
            Assert.Equal(
                Stats.StandardDeviation<int, double>(s_offsets) * 1e306,
                Stats.StandardDeviation<T, double>(sample),
                1e292);
        }
    }

    [Theory]
    [InlineData(-291, 0)]
    [InlineData(-310, 1000)]
    [InlineData(-324, 0)]
    [InlineData(-324, -1000)]
    [InlineData(-390, 1000)]
    [InlineData(-6170, 1000)]
    public void Decimals_BelowTheRangeOfADouble_KeepTheirStatistics(int exponent, int origin)
    {
        // Each of these must be the same as for whole numbers, because it does not depend on the unit.
        int[] whole = Array.ConvertAll(s_offsets, v => origin + v);
        int[] y = [0, 1, 3, 2, 7];
        string[] groups = ["a", "b", "b", "a", "a"];
        AssertShape<Decimal128>();
        AssertShape<NaFloat<Decimal128>>();

        if (exponent >= -398)
        {
            AssertShape<Decimal64>();
            AssertShape<NaFloat<Decimal64>>();
        }

        void AssertShape<T>()
            where T : struct, INumber<T>
        {
            var sample = Array.ConvertAll(whole, v => DecimalNumbers.ParseDecimal<T>(v, exponent));

            AssertSame(
                Stats.PearsonCorrelation<int, int, double>(whole, y), Stats.PearsonCorrelation<T, int, double>(sample, y));
            AssertSame(Stats.Skewness<int, double>(whole), Stats.Skewness<T, double>(sample));
            AssertSame(Stats.Kurtosis<int, double>(whole), Stats.Kurtosis<T, double>(sample));
            AssertSame(
                Stats.DistanceCorrelation<int, int, double>(whole, y), Stats.DistanceCorrelation<T, int, double>(sample, y));
            AssertSame(
                Stats.CorrelationRatio<string, int, double>(groups, whole),
                Stats.CorrelationRatio<string, T, double>(groups, sample));
            AssertSame(
                Distances.Between<int>(whole, y, DistanceMetric.Cosine),
                Distances.Between<T>(sample, Array.ConvertAll(y, T.CreateChecked), DistanceMetric.Cosine));
            AssertSame(ShapiroWilkTest.Normality<int>(whole).PValue, ShapiroWilkTest.Normality<T>(sample).PValue);
            AssertSame(
                ShapiroWilkTest.Normality<int>(whole.AsSpan(0, 3)).PValue,
                ShapiroWilkTest.Normality<T>(sample.AsSpan(0, 3)).PValue);

            // A slope can be too large for a double here, but not the intercept.
            var expected = LinearRegression.Fit<int, int>(whole, y);
            var fit = LinearRegression.Fit<T, int>(sample, y);
            AssertSame(expected.Statistic, fit.Statistic);
            AssertSame(expected.Intercept, fit.Intercept);
        }

        static void AssertSame(double expected, double actual)
        {
            Assert.Equal(expected, actual, 1e-12 * Math.Max(1.0, Math.Abs(expected)));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void CloseDecimals_ThatRoundToZeroOrTheSmallestDouble_KeepTheirDistances(int sign)
    {
        // Half of the smallest double lies between these values, so some round down to zero and the others up.
        int[] offsets = [-3, 1, 4, -2, 7];
        int[] y = [1, 3, 2, 1, 8];
        Check<Decimal64>(2_470_328_229_206_233, -339);
        Check<Decimal128>(
            BigInteger.Parse("2470328229206232720882843964341107", System.Globalization.CultureInfo.InvariantCulture), -357);

        void Check<T>(BigInteger middle, int exponent)
            where T : struct, INumber<T>
        {
            var x = Array.ConvertAll(offsets, v => DecimalNumbers.ParseDecimal<T>(sign * (middle + v), exponent));
            var whole = Array.ConvertAll(offsets, v => sign * v);

            Assert.False(new SampleCenter<T, double>(x).IsConstant);
            Assert.Equal(
                Stats.PearsonCorrelation<int, int, double>(whole, y), Stats.PearsonCorrelation<T, int, double>(x, y), 1e-14);
            Assert.Equal(Stats.Skewness<int, double>(whole), Stats.Skewness<T, double>(x), 1e-14);
            Assert.Equal(LinearRegression.Fit(whole, y).Statistic, LinearRegression.Fit(x, y).Statistic, 1e-14);

            // About zero there is no distance to keep apart from that of each value from zero.
            Assert.Equal(1.0, Math.Abs(new SampleCenter<T, double>(x, aboutZero: true).GetValue(x[4])), 0.5);
        }
    }

    [Fact]
    public void StandardDeviation_OfDecimalsBelowTheRangeOfADouble_IsTheNearestDouble()
    {
        // The second value would round to three times the smallest double, which doubles the result.
        var sample = Array.ConvertAll([0, 14], v => DecimalNumbers.ParseDecimal<Decimal128>(v, -324));
        Assert.Equal(7e-324, Stats.PopulationStandardDeviation<Decimal128, double>(sample));
    }

    [Fact]
    public void GoodnessOfFit_OfDecimalsBelowTheRangeOfADouble_KeepsItsExpectedCount()
    {
        // The expected count is 20 of these units and the squared distances from it add up to 148, which gives 7.4 units.
        var counts = Array.ConvertAll([15, 20, 25, 27, 13], v => DecimalNumbers.ParseDecimal<Decimal64>(v, -322));
        var test = ChiSquaredTest.GoodnessOfFit<Decimal64>(counts);

        Assert.Equal(7.4e-322, test.Statistic);
        Assert.Equal(2e-321, test.SmallestExpectedCount);

        // Both round to zero here.
        test = ChiSquaredTest.GoodnessOfFit<Decimal64>(Array.ConvertAll(counts, v => v * Decimal64.Parse("1e-9", null)));
        Assert.Equal((0.0, 1.0, 0.0), (test.Statistic, test.PValue, test.SmallestExpectedCount));
    }

    [Fact]
    public void Decimals_BelowTheRangeOfADouble_AreConstantOnlyIfTheyAreEqual()
    {
        var unit = Decimal128.Parse("1e-400", System.Globalization.CultureInfo.InvariantCulture);

        Assert.True(new SampleCenter<Decimal128, double>([unit, unit, unit]).IsConstant);
        Assert.True(new SampleCenter<Decimal128, double>([unit, unit, unit], aboutZero: true).IsConstant);
        Assert.True(new SampleCenter<Decimal128, double>([0, 0]).IsConstant);

        var center = new SampleCenter<Decimal128, double>([unit, unit * 2, unit]);
        Assert.False(center.IsConstant);
        Assert.Equal(unit, center.Origin);
    }

    [Fact]
    public void HalfResults_OfWiderSamples_AreComputedInDouble()
    {
        // Every value is infinite in the result type, and none is in double.
        double[] x = Array.ConvertAll(s_offsets, v => 1e6 + v);
        double[] y = [1e7, 1e7 + 2, 1e7 + 1, 1e7 + 5, 1e7 + 9];

        Assert.Equal(
            (Half)Stats.PearsonCorrelation(x, y),
            Stats.PearsonCorrelation<double, double, Half>(x, y));
        Assert.Equal((Half)Stats.Skewness<double>(x), Stats.Skewness<double, Half>(x));
        Assert.Equal((Half)Stats.Kurtosis<double>(x), Stats.Kurtosis<double, Half>(x));
        Assert.Equal((Half)Stats.Variance<double>(x), Stats.Variance<double, Half>(x));
    }

    [Fact]
    public void Decimal32Results_OfWiderSamples_AreComputedInDouble()
    {
        // Every value is infinite in the result type, and none is in double.
        double[] x = Array.ConvertAll(s_offsets, v => Math.ScaleB(1024.0 + v, 315));
        double[] y = Array.ConvertAll([0, 2, 1, 5, 9], v => Math.ScaleB(1e7 + v, 315));
        Assert.True(Decimal32.IsPositiveInfinity(Decimal32.CreateChecked(x[0])));
        Assert.Equal(
            (Decimal32)Stats.PearsonCorrelation(x, y),
            Stats.PearsonCorrelation<double, double, Decimal32>(x, y));
        Assert.Equal((Decimal32)Stats.Skewness<double>(x), Stats.Skewness<double, Decimal32>(x));
        Assert.Equal((Decimal32)Stats.Kurtosis<double>(x), Stats.Kurtosis<double, Decimal32>(x));
    }

    [Fact]
    public void Decimal64Results_OfWiderSamples_MatchTheDoubleOnesOfSmallerSamples()
    {
        // Every value is infinite in the result type, which also does the arithmetic. The offsets fit in it.
        var unit = Decimal128.ScaleB(Decimal128.One, 382);
        var x = Array.ConvertAll(s_offsets, v => (1000 + v) * unit);
        int[] y = [0, 1, 3, 2, 7];
        Assert.True(Decimal64.IsPositiveInfinity(Decimal64.CreateChecked(x[0])));

        AssertNear(
            Stats.PearsonCorrelation<int, int, double>(s_offsets, y),
            Stats.PearsonCorrelation<Decimal128, int, Decimal64>(x, y));
        AssertNear(Stats.Skewness<int, double>(s_offsets), Stats.Skewness<Decimal128, Decimal64>(x));
        AssertNear(Stats.Kurtosis<int, double>(s_offsets), Stats.Kurtosis<Decimal128, Decimal64>(x));

        static void AssertNear(double expected, Decimal64 actual)
        {
            Assert.Equal(expected, double.CreateChecked(actual), 1e-13);
        }
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(-1.0)]
    public void Doubles_GiveTheSameBitsAsTheGeneralSteps(double sign)
    {
        double[][] samples =
        [
            [0.0, -0.0, 0.0],
            [3.25],
            [3.25, 3.25, 3.25],
            [double.Epsilon, 3 * double.Epsilon, 2 * double.Epsilon],
            [1.5 * Math.ScaleB(1, -1024), -Math.ScaleB(1, -1024), Math.ScaleB(1, -1024)],
            [double.MaxValue, double.MinValue],
            [1.0, double.NaN, 2.0],
            [1.0, double.PositiveInfinity, 2.0],
            [double.NegativeInfinity, 1.0, double.PositiveInfinity],
            .. from kind in Enum.GetValues<SampleKind>()
               from seed in Enumerable.Range(0, 50)
               select GeneratedSamples.Create(kind, seed),
        ];

        foreach (var sample in samples)
        {
            var values = Array.ConvertAll(sample, v => sign * v);
            AssertGeneralSteps(values, aboutZero: false);
            AssertGeneralSteps(values, aboutZero: true);
        }
    }

    // NaFloat<double> does the same arithmetic as double, but takes the steps that serve every type.
    private static void AssertGeneralSteps(double[] sample, bool aboutZero)
    {
        var values = Array.ConvertAll(sample, v => (NaFloat<double>)v);
        var expected = new SampleCenter<NaFloat<double>, double>(values, aboutZero);
        var actual = new SampleCenter<double, double>(sample, aboutZero);

        Assert.Equal(expected.Exponent, actual.Exponent);
        Assert.Equal(expected.IsConstant, actual.IsConstant);
        Assert.Equal(expected.ExceedsResult, actual.ExceedsResult);
        AssertSameBits((double)expected.Origin, actual.Origin);
        AssertSameBits(expected.MeanOffset, actual.MeanOffset);

        for (var i = 0; i < sample.Length; i++)
        {
            AssertSameBits(expected.GetValue(values[i]), actual.GetValue(sample[i]));
            AssertSameBits(expected.GetDeviation(values[i]), actual.GetDeviation(sample[i]));
        }

        void AssertSameBits(double expected, double actual)
        {
            // Two NaNs are the same whatever their bits.
            Assert.True(
                double.IsNaN(expected)
                    ? double.IsNaN(actual)
                    : BitConverter.DoubleToInt64Bits(expected) == BitConverter.DoubleToInt64Bits(actual),
                $"Expected {expected:R} and not {actual:R} for [{string.Join(", ", sample)}].");
        }
    }

    private static BigInteger GetOrigin(string position)
    {
        return position switch
        {
            "positive" => BigInteger.One << 1100,
            "negative" => -(BigInteger.One << 1100),

            // The smallest of the offsets leaves a number that rounds to the largest double, and the others do not.
            _ => (BigInteger.One << 1024) - (BigInteger.One << 970) - 1,
        };
    }

    private static void AssertUndefined<T>(T[] sample)
        where T : struct, INumber<T>
    {
        T[] other = [.. Enumerable.Range(1, sample.Length).Select(i => T.CreateChecked(i))];

        Assert.Equal(double.NaN, Stats.PearsonCorrelation<T, T, double>(sample, other));
        Assert.Equal(double.NaN, Stats.PearsonCorrelation<T, T, double>(other, sample));
        Assert.Equal(double.NaN, Stats.Skewness<T, double>(sample));
        Assert.Equal(double.NaN, Stats.Kurtosis<T, double>(sample));
        Assert.Equal(double.NaN, Stats.Variance<T, double>(sample));
        Assert.Equal(double.NaN, Stats.PopulationVariance<T, double>(sample));
        Assert.Equal(double.NaN, Stats.StandardDeviation<T, double>(sample));
        Assert.Equal(double.NaN, ShapiroWilkTest.Normality<T>(sample).Statistic);
        Assert.Equal(double.NaN, Distances.Between<T>(sample, other, DistanceMetric.Correlation));

        var fit = LinearRegression.Fit<T, T>(sample, other);
        Assert.Equal((double.NaN, double.NaN, double.NaN), (fit.Slope, fit.Intercept, fit.PValue));
        fit = LinearRegression.Fit<T, T>(other, sample);
        Assert.Equal((double.NaN, double.NaN, double.NaN), (fit.Slope, fit.Intercept, fit.PValue));
    }
}
