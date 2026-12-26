// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics.Statistics;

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

        Assert.Equal(1.0, SpanPrimitives.PearsonCorrelation<BigInteger, int, double>(x, y));
        Assert.Equal(0.0, SpanPrimitives.Skewness<BigInteger, double>(x));
        Assert.Equal(5.0 / 3.0, SpanPrimitives.Variance<BigInteger, double>(x));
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
        Assert.Equal(0.0, SpanPrimitives.Variance<BigInteger, double>(sample));
        Assert.Equal(double.NaN, SpanPrimitives.Skewness<BigInteger, double>(sample));
        Assert.Equal(double.NaN, SpanPrimitives.Kurtosis<BigInteger, double>(sample));
        Assert.Equal(double.NaN, SpanPrimitives.PearsonCorrelation<BigInteger, BigInteger, double>(sample, other));
        Assert.Equal(double.NaN, SpanPrimitives.PearsonCorrelation<BigInteger, BigInteger, double>(other, sample));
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
                SpanPrimitives.PearsonCorrelation<int, int, double>(s_offsets, y),
                SpanPrimitives.PearsonCorrelation<T, int, double>(sample, y),
                1e-15);
            Assert.Equal(
                SpanPrimitives.Skewness<int, double>(s_offsets), SpanPrimitives.Skewness<T, double>(sample), 1e-14);
            Assert.Equal(
                SpanPrimitives.Kurtosis<int, double>(s_offsets), SpanPrimitives.Kurtosis<T, double>(sample), 1e-14);
            Assert.Equal(
                SpanPrimitives.StandardDeviation<int, double>(s_offsets) * 1e306,
                SpanPrimitives.StandardDeviation<T, double>(sample),
                1e292);
        }
    }

    [Fact]
    public void HalfResults_OfWiderSamples_AreComputedInDouble()
    {
        // Every value is infinite in the result type, and none is in double.
        double[] x = Array.ConvertAll(s_offsets, v => 1e6 + v);
        double[] y = [1e7, 1e7 + 2, 1e7 + 1, 1e7 + 5, 1e7 + 9];

        Assert.Equal(
            (Half)SpanPrimitives.PearsonCorrelation(x, y),
            SpanPrimitives.PearsonCorrelation<double, double, Half>(x, y));
        Assert.Equal((Half)SpanPrimitives.Skewness<double>(x), SpanPrimitives.Skewness<double, Half>(x));
        Assert.Equal((Half)SpanPrimitives.Kurtosis<double>(x), SpanPrimitives.Kurtosis<double, Half>(x));
        Assert.Equal((Half)SpanPrimitives.Variance<double>(x), SpanPrimitives.Variance<double, Half>(x));
    }

    [Fact]
    public void Decimal32Results_OfWiderSamples_AreComputedInDouble()
    {
        // Every value is infinite in the result type, and none is in double.
        double[] x = Array.ConvertAll(s_offsets, v => Math.ScaleB(1024.0 + v, 315));
        double[] y = Array.ConvertAll([0, 2, 1, 5, 9], v => Math.ScaleB(1e7 + v, 315));
        Assert.True(Decimal32.IsPositiveInfinity(Decimal32.CreateChecked(x[0])));
        Assert.Equal(
            (Decimal32)SpanPrimitives.PearsonCorrelation(x, y),
            SpanPrimitives.PearsonCorrelation<double, double, Decimal32>(x, y));
        Assert.Equal((Decimal32)SpanPrimitives.Skewness<double>(x), SpanPrimitives.Skewness<double, Decimal32>(x));
        Assert.Equal((Decimal32)SpanPrimitives.Kurtosis<double>(x), SpanPrimitives.Kurtosis<double, Decimal32>(x));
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
            SpanPrimitives.PearsonCorrelation<int, int, double>(s_offsets, y),
            SpanPrimitives.PearsonCorrelation<Decimal128, int, Decimal64>(x, y));
        AssertNear(SpanPrimitives.Skewness<int, double>(s_offsets), SpanPrimitives.Skewness<Decimal128, Decimal64>(x));
        AssertNear(SpanPrimitives.Kurtosis<int, double>(s_offsets), SpanPrimitives.Kurtosis<Decimal128, Decimal64>(x));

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

        Assert.Equal(double.NaN, SpanPrimitives.PearsonCorrelation<T, T, double>(sample, other));
        Assert.Equal(double.NaN, SpanPrimitives.PearsonCorrelation<T, T, double>(other, sample));
        Assert.Equal(double.NaN, SpanPrimitives.Skewness<T, double>(sample));
        Assert.Equal(double.NaN, SpanPrimitives.Kurtosis<T, double>(sample));
        Assert.Equal(double.NaN, SpanPrimitives.Variance<T, double>(sample));
        Assert.Equal(double.NaN, SpanPrimitives.PopulationVariance<T, double>(sample));
        Assert.Equal(double.NaN, SpanPrimitives.StandardDeviation<T, double>(sample));
        Assert.Equal(double.NaN, ShapiroWilkTest.Normality<T>(sample).Statistic);
        Assert.Equal(double.NaN, Distances.Between<T>(sample, other, DistanceMetric.Correlation));

        var fit = LinearRegression.Fit<T, T>(sample, other);
        Assert.Equal((double.NaN, double.NaN, double.NaN), (fit.Slope, fit.Intercept, fit.PValue));
        fit = LinearRegression.Fit<T, T>(other, sample);
        Assert.Equal((double.NaN, double.NaN, double.NaN), (fit.Slope, fit.Intercept, fit.PValue));
    }
}
