// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using static Axiotypic.Numerics.DecimalNumbers;

namespace Axiotypic.Statistics;

public sealed class ShapiroWilkTestTests
{
    [Fact]
    public void ThreeValues_UseTheExactDistribution()
    {
        var symmetric = ShapiroWilkTest.Normality(new[] { 1, 0, 2 });
        Assert.Equal(1.0, symmetric.Statistic);
        Assert.Equal(1.0, symmetric.PValue, 1e-15);

        var tied = ShapiroWilkTest.Normality(new[] { 3, 5, 5 });
        Assert.Equal(0.75, tied.Statistic, 1e-15);
        Assert.Equal(0.0, tied.PValue);

        // The p-value is still measurable when W rounds to the same value as a tie.
        var near = ShapiroWilkTest.Normality(new[] { 0.0, 1e-20, 1.0 });
        Assert.Equal(0.75, near.Statistic, 1e-15);
        Assert.Equal(3 * Math.Sqrt(3) / Math.PI * 1e-20, near.PValue, 1e-35);
    }

    [Fact]
    public void ThreeValues_KeepANarrowGapAtEitherEndOfAWideIntegerRange()
    {
        var nearZero = ShapiroWilkTest.Normality(new[] { 0L, 1L, long.MaxValue });
        var nearMaximum = ShapiroWilkTest.Normality(new[] { long.MaxValue - 1, 0L, long.MaxValue });

        Assert.True(nearZero.PValue > 0.0);
        Assert.Equal(nearZero, nearMaximum);
    }

    [Fact]
    public void ThreeValues_OfDecimal32_KeepTheirGaps()
    {
        Check<Decimal32>();
        Check<NaFloat<Decimal32>>();

        static void Check<T>()
            where T : struct, INumberBase<T>
        {
            // The first two are close together. In the second sample, seven digits cannot hold the larger gap. The p-values
            // are 6/π (asin √W - asin √0.75), calculated from the exact W with 60 digits.
            CheckSample([1_000_001, 1_000_002, 90_000_000], -7, 0.750000008426966387, 1.85841203836129963e-8);
            CheckSample([15, 55, 100_000_100], -2, 0.750000299999745, 6.61594244469865090e-7);

            static void CheckSample(int[] digits, int exponent, double statistic, double pValue)
            {
                var result = ShapiroWilkTest.Normality(Array.ConvertAll(digits, v => ParseDecimal<T>(v, exponent)));
                Assert.Equal(statistic, result.Statistic, 1e-15);
                Assert.Equal(1.0, result.PValue / pValue, 1e-14);
            }
        }
    }

    [Fact]
    public void ThreeValues_BeyondTheRangeOfADouble_KeepBothResults()
    {
        var h = BigInteger.One << 1100;
        var near = ShapiroWilkTest.Normality(new[] { 0, 1, 5 });

        Assert.Equal(near, ShapiroWilkTest.Normality(new[] { h, h + 1, h + 5 }));
        Assert.Equal(near, ShapiroWilkTest.Normality(new[] { -h - 1, -h - 5, -h }));
    }

    [Fact]
    public void Sorting_DoesNotChangeTheSource()
    {
        float[] sample = [7, 9, 2, 0, 4, 3, 8];
        var original = sample.ToArray();
        var series = Series.Create(sample);
        var result = ShapiroWilkTest.Normality(series);
        Assert.Equal(original, sample);
        Assert.Equal(original, series.ToArray());
        Assert.Equal(result, ShapiroWilkTest.Normality(original.Order().ToArray()));
        Assert.Equal(result, ShapiroWilkTest.Normality(original.OrderDescending().ToArray()));
    }

    [Fact]
    public void ShiftScaleAndReflection_KeepBothResults()
    {
        int[] values = [-4, 2, -2, 0, 1, 2, 4, 7, -3, 2, 1, 7];
        var result = ShapiroWilkTest.Normality(values);
        Check(Array.ConvertAll(values, i => (long.MaxValue - 8) + i));
        Check(Array.ConvertAll(values, i => decimal.MaxValue - 10 - i));
        Check(Array.ConvertAll(values, i => (NaInt<int>)(i + 100)));
        Check(Array.ConvertAll(values, i => Math.ScaleB((double)i, 1021)));
        Check(Array.ConvertAll(values, i => -i * double.Epsilon));
        Check(Array.ConvertAll(values, i => (Half)i));

        // These are too large for a double, and the distances between them are not.
        Check(Array.ConvertAll(values, i => (BigInteger.One << 1100) + i));
        Check(Array.ConvertAll(values, i => i - (BigInteger.One << 1100)));
        Check(Array.ConvertAll(values, i => Decimal128.CreateChecked(1000 + i) * Decimal128.CreateChecked(1e307)));

        void Check<T>(T[] sample) where T : struct, INumberBase<T>
        {
            var actual = ShapiroWilkTest.Normality(sample);
            Assert.Equal(result.Statistic, actual.Statistic, 1e-15);
            Assert.Equal(result.PValue, actual.PValue, 1e-14);
        }
    }

    [Fact]
    public void AboveFiveThousand_StillReturnsTheStatisticAndApproximation()
    {
        var result = ShapiroWilkTest.Normality(Enumerable.Range(1, 5001).ToArray());
        Assert.InRange(result.Statistic, 0.954, 0.956);
        Assert.InRange(result.PValue, double.Epsilon, 1e-35);
    }

    [Fact]
    public void ConstantOrNonFiniteSample_HasNoStatistic()
    {
        double[] equal = [1, 1, 1, 1];
        NaInt<int>[] missing = [1, NaInt<int>.Na, 3];
        var invalid = new ShapiroWilkTestResult { Statistic = double.NaN, PValue = double.NaN };
        Assert.Equal(invalid, ShapiroWilkTest.Normality(equal));
        Assert.Equal(invalid, ShapiroWilkTest.Normality(Series.Create(missing)));
        Assert.Equal(invalid, ShapiroWilkTest.Normality(Enumerable.Repeat(BigInteger.One << 1100, 4).ToArray()));
        foreach (var value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Assert.Equal(invalid, ShapiroWilkTest.Normality(new[] { 1, 2, 3, value }));
        }
    }

    [Fact]
    public void MissingOrShortSample_IsRejected()
    {
        Assert.Throws<ArgumentNullException>(() => ShapiroWilkTest.Normality((IReadOnlySeries<double>)null!));
        for (var length = 0; length < 3; length++)
        {
            Assert.Throws<NumericsArgumentException>(() => ShapiroWilkTest.Normality(new double[length]));
        }
    }
}
