// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public sealed class DescriptiveStatisticsTests
{
    // -------- Quantiles --------

    [Fact]
    public void Quantile_OfIntegers_ComputesInTheResultType()
    {
        int[] values = [4, 1, 3, 2];
        NaInt<int>[] present = [4, 1, 3, 2];

        Assert.Equal(1.75, Stats.Quantile<int, double>(values, 0.25));
        Assert.Equal(1.75, Series.Create(present).Quantile<NaInt<int>, double>(0.25));
        Assert.Equal([1.75, 2.5, 3.25], Series.Create(values).Quantiles<int, double>());
        Assert.Equal([1.0, 4.0], Series.Create(values).Quantiles<int, double>([0.0, 1.0]));
    }

    [Fact]
    public void Quantiles_OfAMissingInteger_AreNaN()
    {
        NaInt<int>[] values = [4, NaInt<int>.Na, 3, 2];

        Assert.All(Enum.GetValues<QuantileMethod>(), method =>
        {
            Assert.True(double.IsNaN(Stats.Quantile<NaInt<int>, double>(values, 1.0, method)));
            Assert.All(
                Series.Create(values).Quantiles<NaInt<int>, double>(4, method), q => Assert.True(double.IsNaN(q)));
        });
    }

    [Fact]
    public void Quantiles_AtEqualIntervals_MatchTheSameProbabilities()
    {
        double[] values = [5.0, 1.0, 4.0, 2.0, 3.0, 9.0, 7.0];

        Assert.All(Enum.GetValues<QuantileMethod>(), method =>
        {
            var cuts = Series.Create(values).Quantiles(4, method);
            Assert.Equal(Series.Create(values).Quantiles([0.25, 0.5, 0.75], method), cuts);
        });
    }

    [Fact]
    public void Quantiles_WhoseCutPointsFallOnValues_AreThoseValues()
    {
        // As a probability, 7/100 of 100 values rounds just past the seventh. NumPy returns the eighth too.
        var values = Enumerable.Range(1, 100).Select(i => (double)i).ToArray();
        var percentiles = Series.Create(values).Quantiles(100, QuantileMethod.InvertedCdf);

        Assert.Equal(values[..99], percentiles);
        Assert.Equal(8.0, Stats.Quantile<double>(values, 0.07, QuantileMethod.InvertedCdf));
    }

    [Fact]
    public void Quantile_AtOneHalf_IsExactlyTheMedian()
    {
        for (var i = 1; i <= 1_000; i++)
        {
            double[] values = [i / 7.0, i * i / 3.0];
            var median = Stats.Median<double>(values);

            Assert.Equal(median, Stats.Quantile<double>(values, 0.5));
            Assert.Equal(median, Stats.Describe<double>(values).Median);
        }
    }

    [Fact]
    public void Quantiles_WithOneExplicitType_UseTheSingleTypeForm()
    {
        double[] values = [1.0, 2.0, 3.0];
        var cuts = new double[1];

        Stats.Quantiles<double>(values, cuts);
        Assert.Equal([2.0], cuts);

        Stats.Quantiles<double>(values, [1.0], cuts);
        Assert.Equal([3.0], cuts);
    }

    [Fact]
    public void Quantiles_OfASingleValue_AreThatValue()
    {
        Assert.All(Enum.GetValues<QuantileMethod>(), method =>
            Assert.Equal([7.0, 7.0, 7.0], Series.Create([7.0]).Quantiles([0.0, 0.4, 1.0], method)));
    }

    [Fact]
    public void Quantiles_CanOverwriteTheInput()
    {
        double[] values = [5.0, 1.0, 4.0, 2.0, 3.0];

        Stats.Quantiles(values, [0.0, 0.5, 1.0], values.AsSpan(0, 3));

        Assert.Equal([1.0, 3.0, 5.0, 2.0, 3.0], values);
    }

    [Fact]
    public void Quantiles_RejectBadArguments()
    {
        double[] values = [1.0, 2.0];
        var unknown = (QuantileMethod)9;

        _ = Assert.Throws<ArgumentOutOfRangeException>(
            "probability", () => Stats.Quantile<double>(values, -0.1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(
            "probabilities", () => Series.Create(values).Quantiles([0.5, -0.1]));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Stats.Quantile<double>(values, 1.1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Stats.Quantile<double>(values, double.NaN));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Stats.Quantile<double>(values, 0.5, unknown));
        // Validate the method before trying to allocate a result of this length.
        _ = Assert.Throws<ArgumentOutOfRangeException>(
            "method", () => Series.Create(values).Quantiles(int.MaxValue, unknown));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Series.Create(values).Describe((QuantileMethod)(-1)));
        _ = Assert.Throws<EmptySequenceException>(() => Stats.Quantile<double>([], 0.5));
        _ = Assert.Throws<NumericsArgumentException>(() =>
            Stats.Quantiles<double, double>(values, [0.5], new double[2]));
    }

    // -------- Skewness and kurtosis --------

    [Fact]
    public void SkewnessAndKurtosis_OfIntegers_MatchTheSameDoubles()
    {
        int[] integers = [3, 1, 4, 1, 5, 9, 2, 6];
        double[] doubles = [3, 1, 4, 1, 5, 9, 2, 6];
        NaInt<int>[] present = [3, 1, 4, 1, 5, 9, 2, 6];

        Assert.Equal(Stats.Skewness<double>(doubles), Stats.Skewness<int, double>(integers));
        Assert.Equal(Stats.Kurtosis<double>(doubles), Stats.Kurtosis<int, double>(integers));
        Assert.Equal(
            Stats.Skewness<double>(doubles), Series.Create(present).Skewness<NaInt<int>, double>());
        Assert.Equal(
            Stats.PopulationKurtosis<double>(doubles),
            Series.Create(present).PopulationKurtosis<NaInt<int>, double>());
    }

    [Fact]
    public void SkewnessAndKurtosis_InDecimal128_KeepItsDigits()
    {
        // From mpmath with 50 digits.
        var skewness = Decimal128.Parse("1.442435931794013399332417184471908", CultureInfo.InvariantCulture);
        var kurtosis = Decimal128.Parse("2.132142990922598609047434728864139", CultureInfo.InvariantCulture);
        var tolerance = Decimal128.Parse("1e-31", CultureInfo.InvariantCulture);
        Decimal128[] values = [1, 2, 4, 9, 17, 18, 40];
        var summary = Stats.Describe<Decimal128>(values);

        AssertClose(skewness, Stats.Skewness<Decimal128>(values));
        AssertClose(skewness, summary.Skewness);
        AssertClose(kurtosis, Stats.Kurtosis<Decimal128>(values));
        AssertClose(kurtosis, summary.Kurtosis);

        void AssertClose(Decimal128 expected, Decimal128 actual) =>
            Assert.InRange(Decimal128.Abs(actual - expected), Decimal128.Zero, tolerance);
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(0.0)]
    [InlineData(1e300)]
    public void SkewnessAndKurtosis_OfEqualValues_AreNaN(double value)
    {
        // A naive mean of ten copies of 0.1 can differ from 0.1 and suggest a spread.
        var values = Enumerable.Repeat(value, 10).ToArray();

        AssertNoShape(values);
        Assert.True(double.IsNaN(Stats.PearsonCorrelation<double>(values, [1, 2, 3, 4, 5, 6, 7, 8, 9, 10])));
        Assert.True(double.IsNaN(Stats.SpearmanCorrelation<double>([1, 2, 3, 4, 5, 6, 7, 8, 9, 10], values)));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void SkewnessAndKurtosis_WithAMissingOrInfiniteValue_AreNaN(double value)
    {
        AssertNoShape([1.0, 2.0, value, 4.0, 8.0]);
        AssertNoShape([value, 2.0, 3.0, 4.0, 8.0]);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(3_000)]
    [InlineData(70_000)]
    public void Statistics_InANarrowType_AreTheDoubleResultsRounded(int count)
    {
        // In the longer samples the sum and some squares exceed Half.MaxValue, as does the last sample size.
        var x = new Half[count];
        var y = new Half[count];

        for (var i = 0; i < count; i++)
        {
            x[i] = (Half)(-100.0 * Math.Log(1.0 - ((i + 0.5) / count)));
            y[i] = (Half)((double)x[i] + (i * 7919L % count * 100.0 / count));
        }

        AssertRounded<Half>(x, y);
        AssertRounded<BFloat16>(Array.ConvertAll(x, v => (BFloat16)v), Array.ConvertAll(y, v => (BFloat16)v));
        AssertRounded<float>(Array.ConvertAll(x, v => (float)v), Array.ConvertAll(y, v => (float)v));
    }

    [Fact]
    public void Statistics_NearTheLargestDouble_MatchSmallerValues()
    {
        double[] sameSign = [1e308, 1.1e308, 1.5e308, 0.9e308];
        double[] bothSigns = [-1.7e308, 1.7e308, 1.7e308, 0.0];
        double[] other = [1.0, 2.0, 4.0, 3.0];

        foreach (var values in new[] { sameSign, bothSigns })
        {
            var small = Array.ConvertAll(values, v => v / 1e308);

            Assert.Equal(Stats.Skewness<double>(small), Stats.Skewness<double>(values), 1e-12);
            Assert.Equal(Stats.Kurtosis<double>(small), Stats.Kurtosis<double>(values), 1e-12);
            Assert.Equal(
                Stats.PearsonCorrelation<double>(small, other),
                Stats.PearsonCorrelation<double>(values, other),
                1e-12);
        }
    }

    [Fact]
    public void SkewnessAndKurtosis_RejectSamplesThatAreTooSmall()
    {
        _ = Assert.Throws<NumericsArgumentException>(() => Stats.Skewness<double>([1.0, 2.0]));
        _ = Assert.Throws<NumericsArgumentException>(() => Stats.Kurtosis<double>([1.0, 2.0, 4.0]));
        _ = Assert.Throws<EmptySequenceException>(() => Stats.PopulationSkewness<double>([]));
        _ = Assert.Throws<EmptySequenceException>(() => Stats.PopulationKurtosis<double>([]));
        _ = Assert.Throws<ArgumentNullException>(() => ((IReadOnlySeries<double>)null!).Skewness());
    }

    // -------- Describe --------

    [Fact]
    public void Describe_OfIntegers_SummarizesTheSample()
    {
        var summary = Series.Create([4, 1, 3, 2]).Describe<int, double>();

        Assert.Equal(4, summary.Count);
        Assert.Equal(2.5, summary.Mean);
        Assert.Equal(1.0, summary.Minimum);
        Assert.Equal(1.75, summary.LowerQuartile);
        Assert.Equal(2.5, summary.Median);
        Assert.Equal(3.25, summary.UpperQuartile);
        Assert.Equal(4.0, summary.Maximum);
        Assert.Equal(0.0, summary.Skewness);
        Assert.Equal(1.25, Series.Create([4, 1, 3, 2]).Describe<int, double>(QuantileMethod.Weibull).LowerQuartile);
    }

    [Fact]
    public void Describe_OfASmallSample_LeavesOutWhatItCannotEstimate()
    {
        var one = Stats.Describe<double>([5.0]);
        var three = Stats.Describe<double>([1.0, 2.0, 4.0]);

        Assert.Equal((5.0, 5.0, 5.0, 5.0), (one.Mean, one.Minimum, one.Median, one.Maximum));
        Assert.True(double.IsNaN(one.StandardDeviation));
        Assert.True(double.IsNaN(one.Skewness));
        Assert.False(double.IsNaN(three.StandardDeviation));
        Assert.False(double.IsNaN(three.Skewness));
        Assert.True(double.IsNaN(three.Kurtosis));
        _ = Assert.Throws<EmptySequenceException>(() => Stats.Describe<double>([]));
    }

    [Fact]
    public void Describe_WithAMissingValue_KeepsOnlyTheCount()
    {
        NaInt<int>[] values = [1, 2, NaInt<int>.Na, 4, 8];

        var summary = Series.Create(values).Describe<NaInt<int>, double>();

        Assert.Equal(5, summary.Count);
        double[] statistics =
        [
            summary.Mean, summary.StandardDeviation, summary.Minimum, summary.LowerQuartile, summary.Median,
            summary.UpperQuartile, summary.Maximum, summary.Skewness, summary.Kurtosis,
        ];
        Assert.All(statistics, s => Assert.True(double.IsNaN(s)));
    }

    // -------- Correlation --------

    [Fact]
    public void Correlations_OfAStraightLine_AreExactlyOne()
    {
        double[] x = [0.1, 0.2, 0.3, 0.7, 1.9];
        var y = Array.ConvertAll(x, v => (3.0 * v) + 0.1);
        var negative = Array.ConvertAll(x, v => -v);

        Assert.InRange(Stats.PearsonCorrelation<double>(x, y), 1.0 - 1e-15, 1.0);
        Assert.InRange(Stats.PearsonCorrelation<double>(x, negative), -1.0, -1.0 + 1e-15);
        Assert.Equal(1.0, Stats.SpearmanCorrelation<double>(x, y), 1e-15);
        Assert.Equal(-1.0, Stats.SpearmanCorrelation<double>(x, negative), 1e-15);
    }

    [Fact]
    public void Correlations_AcceptSeriesOfDifferentTypes()
    {
        var ages = Series.Create([2, 3, 5, 8]);
        var scores = Series.Create([1.5, 2.5, 2.0, 9.0]);
        double[] agesAsDoubles = [2, 3, 5, 8];

        Assert.Equal(
            Stats.PearsonCorrelation<double>(agesAsDoubles, scores.AsReadOnlySpan()),
            ages.PearsonCorrelation<int, double, double>(scores));
        Assert.Equal(0.8, ages.SpearmanCorrelation<int, double, double>(scores), 1e-15);
    }

    [Fact]
    public void SpearmanCorrelation_RanksLongsThatRoundToTheSameDouble()
    {
        long[] x = [(1L << 53) + 1, 1L << 53, (1L << 53) + 2];
        int[] y = [2, 1, 3];

        Assert.Equal(1.0, Stats.SpearmanCorrelation<long, int, double>(x, y), 1e-15);
    }

    [Fact]
    public void Correlations_WithAnInfinity_UseOnlyItsOrder()
    {
        double[] x = [1.0, 2.0, double.PositiveInfinity];
        double[] y = [4.0, 5.0, 6.0];

        Assert.True(double.IsNaN(Stats.PearsonCorrelation<double>(x, y)));
        Assert.Equal(1.0, Stats.SpearmanCorrelation<double>(x, y), 1e-15);
    }

    [Fact]
    public void Correlations_WithAMissingValueOnEitherSide_AreNaN()
    {
        NaInt<int>[] missing = [1, NaInt<int>.Na, 3];
        int[] present = [1, 2, 3];

        Assert.True(double.IsNaN(Stats.PearsonCorrelation<NaInt<int>, int, double>(missing, present)));
        Assert.True(double.IsNaN(Stats.PearsonCorrelation<int, NaInt<int>, double>(present, missing)));
        Assert.True(double.IsNaN(Stats.SpearmanCorrelation<NaInt<int>, int, double>(missing, present)));
        Assert.True(double.IsNaN(Stats.SpearmanCorrelation<int, NaInt<int>, double>(present, missing)));
    }

    [Fact]
    public void Correlations_RejectUnpairedAndSingleValues()
    {
        var two = Series.Create([1.0, 2.0]);
        var three = Series.Create([1.0, 2.0, 3.0]);
        var one = Series.Create([1.0]);

        _ = Assert.Throws<NumericsArgumentException>(() => two.PearsonCorrelation(three));
        _ = Assert.Throws<NumericsArgumentException>(() => two.SpearmanCorrelation(three));
        _ = Assert.Throws<NumericsArgumentException>(() => one.PearsonCorrelation(one));
        _ = Assert.Throws<NumericsArgumentException>(() => one.SpearmanCorrelation(one));
        _ = Assert.Throws<ArgumentNullException>(() => two.PearsonCorrelation(null!));
    }

    [Theory]
    [InlineData(double.Epsilon)]
    [InlineData(1024 * double.Epsilon)]
    [InlineData(2.2250738585072014E-308)]
    public void Statistics_NearTheSmallestDouble_MatchLargerValues(double unit)
    {
        // Whole multiples of these units are exact, and their mean is not.
        double[] large = [0.0, 1.0, 3.0, 10.0];
        double[] other = [1.0, 2.0, 4.0, 3.0];
        var small = Array.ConvertAll(large, v => v * unit);

        Assert.Equal(1.0, Stats.PearsonCorrelation<double>([0.0, unit], [1.0, 2.0]), 1e-15);
        Assert.Equal(Stats.Skewness<double>(large), Stats.Skewness<double>(small), 1e-12);
        Assert.Equal(Stats.Kurtosis<double>(large), Stats.Kurtosis<double>(small), 1e-12);
        Assert.Equal(
            Stats.PearsonCorrelation<double>(large, other),
            Stats.PearsonCorrelation<double>(small, other),
            1e-12);
    }

    [Fact]
    public void Quantile_NarrowResult_IsRoundedOnce()
    {
        // In Half the weight rounds to one and the difference to 10,000, which gave 0, above the largest value.
        Half[] values = [(Half)(-10_000), (Half)(-1)];

        Assert.Equal((Half)(-2), Stats.Quantile<Half>(values, 0.9999));
        Assert.Equal((BFloat16)(-2), Stats.Quantile<int, BFloat16>([-10_000, -1], 0.9999));

        // These values do not fit in Half, but their median does.
        ReadOnlySpan<int> wide = [-100_000, 100_000];
        Span<Half> cutPoint = stackalloc Half[1];
        Stats.Quantiles(wide, cutPoint);

        Assert.Equal(Half.Zero, Stats.Quantile<int, Half>(wide, 0.5));
        Assert.Equal(Half.Zero, cutPoint[0]);
        Assert.Equal(Half.Zero, Stats.Describe<int, Half>(wide).Median);
    }

    [Fact]
    public void Quantiles_KeepTheRemainderWhenWeightedValuesHaveOppositeSigns()
    {
        // The lower quartile is (3a + b) / 4. Each value loses its last digit in double precision.
        const long unit = 1L << 60;
        long[] values = [(3 * unit) + 1, 1 - unit];
        Assert.Equal(1.0, Stats.Quantile<long, double>(values, 0.25));
        Assert.Equal(1.0, Stats.Describe<long, double>(values).LowerQuartile);
        Assert.Equal(1f, Stats.Quantile<NaInt<long>, float>([1 - unit, (3 * unit) + 1], 0.25));

        // The same calculation still gives one when both values would convert to infinities.
        var large = BigInteger.One << 1_100;
        Assert.Equal(1.0, Stats.Quantile<BigInteger, double>([1 - large, (3 * large) + 1], 0.25));

        // These decimal values cancel exactly at the upper quartile. The sort must keep the
        // original neighbors even when the caller asks for quantiles out of order.
        Span<double> cuts = stackalloc double[3];
        Stats.Quantiles<decimal, double>([0.1m, -0.3m], [0.75, 0.0, 0.5], cuts);
        Assert.Equal([0.0, -0.3, -0.1], cuts.ToArray());
    }

    [Fact]
    public void Quantiles_FindThePairAcrossZeroBeforeConvertingTinyDecimals()
    {
        // The midpoint is 3e-324, which rounds to the smallest positive double. Converting the
        // endpoints first would give zero and that smallest double, whose midpoint rounds to zero.
        var negative = Decimal128.Parse("-1e-324", CultureInfo.InvariantCulture);
        var positive = Decimal128.Parse("7e-324", CultureInfo.InvariantCulture);
        Decimal128[] values = [positive, -1, 1, negative];
        Assert.Equal(double.Epsilon, Stats.Quantile<Decimal128, double>(values, 0.5));
        Assert.Equal(double.Epsilon, Stats.Describe<Decimal128, double>(values).Median);
        Assert.Equal(0, Stats.Quantile<Decimal128, double>([negative, Decimal128.Zero, positive], 0.5));
    }

    [Fact]
    public void Quantiles_KeepTheMidpointWhenLargeOppositeValuesNearlyCancel()
    {
        long[] values = [long.MaxValue, long.MinValue, long.MaxValue - 1, long.MinValue];
        // The two middle values sum to -2. Both positive values round to the same double.
        Assert.Equal(-1.0, Stats.Quantile<long, double>(values, 0.5));
        Assert.Equal(-1.0, Stats.Describe<long, double>(values).Median);

        Span<double> cuts = stackalloc double[3];
        Stats.Quantiles(values, cuts);
        Assert.Equal(-1.0, cuts[1]);
        Stats.Quantiles(values, [1.0, 0.5, 0.0], cuts);
        Assert.Equal(-1.0, cuts[1]);

        // The input type keeps the low digits even when conversion to double gives two infinities.
        var large = BigInteger.One << 1_100;
        Assert.Equal(0.5, Stats.Quantile<BigInteger, double>([-large, large + 1], 0.5));
        Assert.Equal(0.5, Stats.Median<BigInteger, double>([-large, large + 1]));

        var upper = (Decimal64)9_999_999_999_999_999m;
        var lower = (Decimal64)(-9_999_999_999_999_998m);
        Assert.Equal(0.5, Stats.Quantile<Decimal64, double>([lower, upper], 0.5));
        Assert.Equal(0.5, Stats.Median<Decimal64, double>([lower, upper]));
    }

    [Fact]
    public void Median_NarrowResult_IsRoundedOnce()
    {
        // The middle values do not fit in the result type, but the median does.
        AssertMedian<double, Half>([-100_000, 100_000], Half.Zero);
        AssertMedian<double, Half>([-100_000, 40_000], (Half)(-30_000));
        AssertMedian<int, Half>([65_000, 66_000], (Half)65_500);
        AssertMedian<double, BFloat16>([-1e300, 1e300], BFloat16.Zero);
        AssertMedian<double, NaFloat<BFloat16>>([-1e300, 1e300], new(BFloat16.Zero));
        AssertMedian<double, float>([-1e300, 1e300], 0f);
        AssertMedian<double, NaFloat<Half>>([-100_000, 40_000], new((Half)(-30_000)));
        AssertMedian<NaFloat<double>, NaFloat<float>>([-1e300, 1e300], new(0f));

        // Rounding each value first gives 5.7349997.
        AssertMedian<double, float>([6.98, 4.49], 5.735f);
        AssertMedian<double, NaFloat<float>>([6.98, 4.49], new(5.735f));

        // These pairs round to opposite doubles, though their sums are -1, -2 and 1.
        AssertMedian<long, double>([long.MinValue, long.MaxValue], -0.5);
        AssertMedian<NaInt<long>, double>([long.MinValue, long.MaxValue - 1], -1.0);
        AssertMedian<decimal, float>([decimal.MaxValue, decimal.MinValue + 1], 0.5f);

        static void AssertMedian<T, TResult>(T[] values, TResult expected)
            where T : struct, INumber<T>
            where TResult : struct, INumberBase<TResult>
        {
            T[] sorted = [.. values];
            T[] padded = [values[0], T.Zero, values[1]];

            Assert.Equal(expected, Stats.Median<T, TResult>(values));
            Assert.Equal(expected, Series.Create(values).Median<T, TResult>());
            Assert.Equal(expected, Stats.Median<T, TResult>(padded.AsReadOnlyTensorSpan([2], [2])));
            Assert.Equal(expected, Stats.Median<T, TResult, Comparer<T>>(sorted, Comparer<T>.Default));
            Assert.Equal(
                expected,
                Stats.Median<T, TResult, Comparer<T>>(
                    padded.AsTensorSpan([2], [2]), Comparer<T>.Default));
        }
    }

    [Fact]
    public void Median_AMiddleValueOutsideAnIntegerResult_Throws()
    {
        Assert.Equal(4, Stats.Median<int, byte>([-2, 4], MedianMethod.LargerOfMiddleTwo));
        Assert.Equal(4, Stats.Median<int, byte>([-2, 4, 300]));

        AssertThrows([1, 300, 400], MedianMethod.MeanOfMiddleTwo);
        AssertThrows([-2, 4], MedianMethod.MeanOfMiddleTwo);
        AssertThrows([-2, 4], MedianMethod.SmallerOfMiddleTwo);
        AssertThrows([4, 300], MedianMethod.LargerOfMiddleTwo);

        static void AssertThrows(int[] values, MedianMethod method)
        {
            _ = Assert.Throws<OverflowException>(() => Stats.Median<int, byte>(values, method));
        }
    }

    [Fact]
    public void Quantile_MedianUnbiased_KeepsExactPositions()
    {
        const QuantileMethod Method = QuantileMethod.MedianUnbiased;

        Assert.Equal(0.0, Stats.Quantile<double>([-1e16, 1e16], 0.5, Method));
        Assert.Equal(0.0, Stats.Describe<double>([-1e16, 1e16], Method).Median);

        Span<double> cutPoints = stackalloc double[4];
        Stats.Quantiles<double>([0.0, 1e16, 1e16], cutPoints, Method);

        Assert.Equal(0.0, cutPoints[0]);
    }

    [Fact]
    public void Statistics_CloseLargeIntegers_MatchSmallOnes()
    {
        // Neighboring integers this large become the same double.
        AssertMatchesSmall<long>(1L << 60);
        AssertMatchesSmall<long>(long.MinValue);
        AssertMatchesSmall<long>(long.MaxValue - 10);
        AssertMatchesSmall<ulong>(ulong.MaxValue - 10);
        AssertMatchesSmall<Int128>(Int128.MaxValue - 10);
        AssertMatchesSmall<decimal>(decimal.MaxValue - 10);
        AssertMatchesSmall<NaInt<long>>(new NaInt<long>(1L << 60));

        static void AssertMatchesSmall<T>(T origin)
            where T : struct, INumberBase<T>
        {
            int[] small = [3, 0, 1, 10];
            int[] other = [4, 1, 2, 3];
            var large = Array.ConvertAll(small, v => origin + T.CreateChecked(v));

            Assert.Equal(
                Stats.Skewness<int, double>(small), Stats.Skewness<T, double>(large), 1e-14);
            Assert.Equal(
                Stats.Kurtosis<int, double>(small), Stats.Kurtosis<T, double>(large), 1e-14);
            Assert.Equal(
                Stats.PearsonCorrelation<int, int, double>(small, other),
                Stats.PearsonCorrelation<T, int, double>(large, other),
                1e-14);
            Assert.Equal(
                Stats.StandardDeviation<int, double>(small),
                Stats.Describe<T, double>(large).StandardDeviation,
                1e-14);
        }
    }

    [Fact]
    public void Statistics_IntegersAcrossTheWholeRange_DoNotOverflow()
    {
        ReadOnlySpan<long> signed = [long.MinValue, long.MaxValue, 0];
        ReadOnlySpan<ulong> unsigned = [ulong.MaxValue, 0, 1UL << 63];

        Assert.Equal(0.0, Stats.Skewness<long, double>(signed), 1e-14);
        Assert.Equal(0.0, Stats.Skewness<ulong, double>(unsigned), 1e-14);
        Assert.Equal(-1.0, Stats.PearsonCorrelation<long, int, double>(signed, [3, 1, 2]), 1e-14);
        Assert.Equal(1.0, Stats.PearsonCorrelation<ulong, int, double>(unsigned, [3, 1, 2]), 1e-14);
    }

    [Theory]
    [InlineData(1e308, 1e308, 1e308, 0.0)]
    [InlineData(-1e308, -1e308, -1e308, 0.0)]
    [InlineData(1.2e308, 1.6e308, 1.4e308, 2.8284271247461901e307)]
    [InlineData(-1e308, 1e308, 0.0, 1.4142135623730951e308)]
    [InlineData(1e-200, 3e-200, 2e-200, 1.4142135623730951e-200)]
    public void Describe_ExtremeValues_KeepsAFiniteMeanAndDeviation(
        double first, double second, double mean, double standardDeviation)
    {
        var summary = Stats.Describe<double>([first, second]);

        Assert.Equal(mean, summary.Mean, Math.Abs(mean) * 1e-15);
        Assert.Equal(standardDeviation, summary.StandardDeviation, standardDeviation * 1e-15);
    }

    private static void AssertRounded<T>(T[] x, T[] y)
        where T : struct, IFloatingPointIeee754<T>
    {
        var wide = Array.ConvertAll(x, double.CreateChecked);
        var summary = Stats.Describe<T>(x);

        Assert.Equal(T.CreateChecked(Stats.Skewness<double>(wide)), Stats.Skewness<T>(x));
        Assert.Equal(T.CreateChecked(Stats.Kurtosis<double>(wide)), Stats.Kurtosis<T>(x));
        Assert.Equal(
            T.CreateChecked(Stats.PopulationSkewness<double>(wide)), Stats.PopulationSkewness<T>(x));
        Assert.Equal(
            T.CreateChecked(Stats.PopulationKurtosis<double>(wide)), Stats.PopulationKurtosis<T>(x));
        Assert.Equal(
            T.CreateChecked(Stats.PearsonCorrelation<T, T, double>(x, y)),
            Stats.PearsonCorrelation<T>(x, y));
        Assert.Equal(T.CreateChecked(Stats.Mean<double>(wide)), summary.Mean);
        Assert.Equal(T.CreateChecked(Stats.StandardDeviation<double>(wide)), summary.StandardDeviation);
        Assert.True(T.IsFinite(summary.Mean + summary.StandardDeviation + summary.Skewness + summary.Kurtosis));
    }

    private static void AssertNoShape(double[] values)
    {
        Assert.True(double.IsNaN(Stats.Skewness<double>(values)));
        Assert.True(double.IsNaN(Stats.PopulationSkewness<double>(values)));
        Assert.True(double.IsNaN(Stats.Kurtosis<double>(values)));
        Assert.True(double.IsNaN(Stats.PopulationKurtosis<double>(values)));
    }
}
