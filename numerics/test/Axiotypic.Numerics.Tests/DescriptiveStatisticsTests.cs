// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public sealed class DescriptiveStatisticsTests
{
    // -------- Quantiles --------

    [Fact]
    public void Quantile_OfIntegers_ComputesInTheResultType()
    {
        int[] values = [4, 1, 3, 2];
        NaInt<int>[] present = [4, 1, 3, 2];

        Assert.Equal(1.75, SpanPrimitives.Quantile<int, double>(values, 0.25));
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
            Assert.True(double.IsNaN(SpanPrimitives.Quantile<NaInt<int>, double>(values, 1.0, method)));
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
        Assert.Equal(8.0, SpanPrimitives.Quantile<double>(values, 0.07, QuantileMethod.InvertedCdf));
    }

    [Fact]
    public void Quantile_AtOneHalf_IsExactlyTheMedian()
    {
        for (var i = 1; i <= 1_000; i++)
        {
            double[] values = [i / 7.0, i * i / 3.0];
            var median = SpanPrimitives.Median<double>(values);

            Assert.Equal(median, SpanPrimitives.Quantile<double>(values, 0.5));
            Assert.Equal(median, SpanPrimitives.Describe<double>(values).Median);
        }
    }

    [Fact]
    public void Quantiles_WithOneExplicitType_UseTheSingleTypeForm()
    {
        double[] values = [1.0, 2.0, 3.0];
        var cuts = new double[1];

        SpanPrimitives.Quantiles<double>(values, cuts);
        Assert.Equal([2.0], cuts);

        SpanPrimitives.Quantiles<double>(values, [1.0], cuts);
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

        SpanPrimitives.Quantiles(values, [0.0, 0.5, 1.0], values.AsSpan(0, 3));

        Assert.Equal([1.0, 3.0, 5.0, 2.0, 3.0], values);
    }

    [Fact]
    public void Quantiles_RejectBadArguments()
    {
        double[] values = [1.0, 2.0];
        var unknown = (QuantileMethod)9;

        _ = Assert.Throws<ArgumentOutOfRangeException>(
            "probability", () => SpanPrimitives.Quantile<double>(values, -0.1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(
            "probabilities", () => Series.Create(values).Quantiles([0.5, -0.1]));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => SpanPrimitives.Quantile<double>(values, 1.1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => SpanPrimitives.Quantile<double>(values, double.NaN));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => SpanPrimitives.Quantile<double>(values, 0.5, unknown));
        // Validate the method before trying to allocate a result of this length.
        _ = Assert.Throws<ArgumentOutOfRangeException>(
            "method", () => Series.Create(values).Quantiles(int.MaxValue, unknown));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Series.Create(values).Describe((QuantileMethod)(-1)));
        _ = Assert.Throws<EmptySequenceException>(() => SpanPrimitives.Quantile<double>([], 0.5));
        _ = Assert.Throws<NumericsArgumentException>(() =>
            SpanPrimitives.Quantiles<double, double>(values, [0.5], new double[2]));
    }

    // -------- Skewness and kurtosis --------

    [Fact]
    public void SkewnessAndKurtosis_OfIntegers_MatchTheSameDoubles()
    {
        int[] integers = [3, 1, 4, 1, 5, 9, 2, 6];
        double[] doubles = [3, 1, 4, 1, 5, 9, 2, 6];
        NaInt<int>[] present = [3, 1, 4, 1, 5, 9, 2, 6];

        Assert.Equal(SpanPrimitives.Skewness<double>(doubles), SpanPrimitives.Skewness<int, double>(integers));
        Assert.Equal(SpanPrimitives.Kurtosis<double>(doubles), SpanPrimitives.Kurtosis<int, double>(integers));
        Assert.Equal(
            SpanPrimitives.Skewness<double>(doubles), Series.Create(present).Skewness<NaInt<int>, double>());
        Assert.Equal(
            SpanPrimitives.PopulationKurtosis<double>(doubles),
            Series.Create(present).PopulationKurtosis<NaInt<int>, double>());
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(0.0)]
    [InlineData(1e300)]
    public void SkewnessAndKurtosis_OfEqualValues_AreNaN(double value)
    {
        // The mean of ten 0.1s is not 0.1, which must not read as spread.
        var values = Enumerable.Repeat(value, 10).ToArray();

        AssertNoShape(values);
        Assert.True(double.IsNaN(SpanPrimitives.PearsonCorrelation<double>(values, [1, 2, 3, 4, 5, 6, 7, 8, 9, 10])));
        Assert.True(double.IsNaN(SpanPrimitives.SpearmanCorrelation<double>([1, 2, 3, 4, 5, 6, 7, 8, 9, 10], values)));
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
        // The sum, the squares and, in the last case, the count are all outside Half.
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

            Assert.Equal(SpanPrimitives.Skewness<double>(small), SpanPrimitives.Skewness<double>(values), 1e-12);
            Assert.Equal(SpanPrimitives.Kurtosis<double>(small), SpanPrimitives.Kurtosis<double>(values), 1e-12);
            Assert.Equal(
                SpanPrimitives.PearsonCorrelation<double>(small, other),
                SpanPrimitives.PearsonCorrelation<double>(values, other),
                1e-12);
        }
    }

    [Fact]
    public void SkewnessAndKurtosis_RejectSamplesThatAreTooSmall()
    {
        _ = Assert.Throws<NumericsArgumentException>(() => SpanPrimitives.Skewness<double>([1.0, 2.0]));
        _ = Assert.Throws<NumericsArgumentException>(() => SpanPrimitives.Kurtosis<double>([1.0, 2.0, 4.0]));
        _ = Assert.Throws<EmptySequenceException>(() => SpanPrimitives.PopulationSkewness<double>([]));
        _ = Assert.Throws<EmptySequenceException>(() => SpanPrimitives.PopulationKurtosis<double>([]));
        _ = Assert.Throws<ArgumentNullException>(() => ((IReadOnlySeries<double>)null!).Skewness());
    }

    // -------- Describe --------

    [Fact]
    public void Describe_OfIntegers_SummarisesTheSample()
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
        var one = SpanPrimitives.Describe<double>([5.0]);
        var three = SpanPrimitives.Describe<double>([1.0, 2.0, 4.0]);

        Assert.Equal((5.0, 5.0, 5.0, 5.0), (one.Mean, one.Minimum, one.Median, one.Maximum));
        Assert.True(double.IsNaN(one.StandardDeviation));
        Assert.True(double.IsNaN(one.Skewness));
        Assert.False(double.IsNaN(three.StandardDeviation));
        Assert.False(double.IsNaN(three.Skewness));
        Assert.True(double.IsNaN(three.Kurtosis));
        _ = Assert.Throws<EmptySequenceException>(() => SpanPrimitives.Describe<double>([]));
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

        Assert.InRange(SpanPrimitives.PearsonCorrelation<double>(x, y), 1.0 - 1e-15, 1.0);
        Assert.InRange(SpanPrimitives.PearsonCorrelation<double>(x, negative), -1.0, -1.0 + 1e-15);
        Assert.Equal(1.0, SpanPrimitives.SpearmanCorrelation<double>(x, y), 1e-15);
        Assert.Equal(-1.0, SpanPrimitives.SpearmanCorrelation<double>(x, negative), 1e-15);
    }

    [Fact]
    public void Correlations_AcceptSeriesOfDifferentTypes()
    {
        var ages = Series.Create([2, 3, 5, 8]);
        var scores = Series.Create([1.5, 2.5, 2.0, 9.0]);
        double[] agesAsDoubles = [2, 3, 5, 8];

        Assert.Equal(
            SpanPrimitives.PearsonCorrelation<double>(agesAsDoubles, scores.AsReadOnlySpan()),
            ages.PearsonCorrelation<int, double, double>(scores));
        Assert.Equal(0.8, ages.SpearmanCorrelation<int, double, double>(scores), 1e-15);
    }

    [Fact]
    public void SpearmanCorrelation_RanksLongsThatRoundToTheSameDouble()
    {
        long[] x = [(1L << 53) + 1, 1L << 53, (1L << 53) + 2];
        int[] y = [2, 1, 3];

        Assert.Equal(1.0, SpanPrimitives.SpearmanCorrelation<long, int, double>(x, y), 1e-15);
    }

    [Fact]
    public void Correlations_WithAnInfinity_UseOnlyItsOrder()
    {
        double[] x = [1.0, 2.0, double.PositiveInfinity];
        double[] y = [4.0, 5.0, 6.0];

        Assert.True(double.IsNaN(SpanPrimitives.PearsonCorrelation<double>(x, y)));
        Assert.Equal(1.0, SpanPrimitives.SpearmanCorrelation<double>(x, y), 1e-15);
    }

    [Fact]
    public void Correlations_WithAMissingValueOnEitherSide_AreNaN()
    {
        NaInt<int>[] missing = [1, NaInt<int>.Na, 3];
        int[] present = [1, 2, 3];

        Assert.True(double.IsNaN(SpanPrimitives.PearsonCorrelation<NaInt<int>, int, double>(missing, present)));
        Assert.True(double.IsNaN(SpanPrimitives.PearsonCorrelation<int, NaInt<int>, double>(present, missing)));
        Assert.True(double.IsNaN(SpanPrimitives.SpearmanCorrelation<NaInt<int>, int, double>(missing, present)));
        Assert.True(double.IsNaN(SpanPrimitives.SpearmanCorrelation<int, NaInt<int>, double>(present, missing)));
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

        Assert.Equal(1.0, SpanPrimitives.PearsonCorrelation<double>([0.0, unit], [1.0, 2.0]), 1e-15);
        Assert.Equal(SpanPrimitives.Skewness<double>(large), SpanPrimitives.Skewness<double>(small), 1e-12);
        Assert.Equal(SpanPrimitives.Kurtosis<double>(large), SpanPrimitives.Kurtosis<double>(small), 1e-12);
        Assert.Equal(
            SpanPrimitives.PearsonCorrelation<double>(large, other),
            SpanPrimitives.PearsonCorrelation<double>(small, other),
            1e-12);
    }

    [Fact]
    public void Quantile_NarrowResult_IsRoundedOnce()
    {
        // In Half the weight rounds to one and the difference to 10,000, which gave 0, above the largest value.
        Half[] values = [(Half)(-10_000), (Half)(-1)];

        Assert.Equal((Half)(-2), SpanPrimitives.Quantile<Half>(values, 0.9999));
        Assert.Equal((BFloat16)(-2), SpanPrimitives.Quantile<int, BFloat16>([-10_000, -1], 0.9999));

        // These values do not fit in Half, but their median does.
        ReadOnlySpan<int> wide = [-100_000, 100_000];
        Span<Half> cutPoint = stackalloc Half[1];
        SpanPrimitives.Quantiles(wide, cutPoint);

        Assert.Equal(Half.Zero, SpanPrimitives.Quantile<int, Half>(wide, 0.5));
        Assert.Equal(Half.Zero, cutPoint[0]);
        Assert.Equal(Half.Zero, SpanPrimitives.Describe<int, Half>(wide).Median);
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

        static void AssertMedian<T, TResult>(T[] values, TResult expected)
            where T : struct, INumber<T>
            where TResult : struct, INumberBase<TResult>
        {
            T[] sorted = [.. values];
            T[] padded = [values[0], T.Zero, values[1]];

            Assert.Equal(expected, SpanPrimitives.Median<T, TResult>(values));
            Assert.Equal(expected, Series.Create(values).Median<T, TResult>());
            Assert.Equal(expected, SpanPrimitives.Median<T, TResult>(padded.AsReadOnlyTensorSpan([2], [2])));
            Assert.Equal(expected, SpanPrimitives.Median<T, TResult, Comparer<T>>(sorted, Comparer<T>.Default));
            Assert.Equal(
                expected,
                SpanPrimitives.Median<T, TResult, Comparer<T>>(
                    padded.AsTensorSpan([2], [2]), Comparer<T>.Default));
        }
    }

    [Fact]
    public void Median_AMiddleValueOutsideAnIntegerResult_Throws()
    {
        Assert.Equal(4, SpanPrimitives.Median<int, byte>([-2, 4], MedianMethod.LargerOfMiddleTwo));
        Assert.Equal(4, SpanPrimitives.Median<int, byte>([-2, 4, 300]));

        AssertThrows([1, 300, 400], MedianMethod.MeanOfMiddleTwo);
        AssertThrows([-2, 4], MedianMethod.MeanOfMiddleTwo);
        AssertThrows([-2, 4], MedianMethod.SmallerOfMiddleTwo);
        AssertThrows([4, 300], MedianMethod.LargerOfMiddleTwo);

        static void AssertThrows(int[] values, MedianMethod method)
        {
            _ = Assert.Throws<OverflowException>(() => SpanPrimitives.Median<int, byte>(values, method));
        }
    }

    [Fact]
    public void Quantile_MedianUnbiased_KeepsExactPositions()
    {
        const QuantileMethod Method = QuantileMethod.MedianUnbiased;

        Assert.Equal(0.0, SpanPrimitives.Quantile<double>([-1e16, 1e16], 0.5, Method));
        Assert.Equal(0.0, SpanPrimitives.Describe<double>([-1e16, 1e16], Method).Median);

        Span<double> cutPoints = stackalloc double[4];
        SpanPrimitives.Quantiles<double>([0.0, 1e16, 1e16], cutPoints, Method);

        Assert.Equal(0.0, cutPoints[0]);
    }

    [Fact]
    public void Statistics_CloseLargeIntegers_MatchSmallOnes()
    {
        // Neighbouring integers this large become the same double.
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
                SpanPrimitives.Skewness<int, double>(small), SpanPrimitives.Skewness<T, double>(large), 1e-14);
            Assert.Equal(
                SpanPrimitives.Kurtosis<int, double>(small), SpanPrimitives.Kurtosis<T, double>(large), 1e-14);
            Assert.Equal(
                SpanPrimitives.PearsonCorrelation<int, int, double>(small, other),
                SpanPrimitives.PearsonCorrelation<T, int, double>(large, other),
                1e-14);
            Assert.Equal(
                SpanPrimitives.StandardDeviation<int, double>(small),
                SpanPrimitives.Describe<T, double>(large).StandardDeviation,
                1e-14);
        }
    }

    [Fact]
    public void Statistics_IntegersAcrossTheWholeRange_DoNotOverflow()
    {
        ReadOnlySpan<long> signed = [long.MinValue, long.MaxValue, 0];
        ReadOnlySpan<ulong> unsigned = [ulong.MaxValue, 0, 1UL << 63];

        Assert.Equal(0.0, SpanPrimitives.Skewness<long, double>(signed), 1e-14);
        Assert.Equal(0.0, SpanPrimitives.Skewness<ulong, double>(unsigned), 1e-14);
        Assert.Equal(-1.0, SpanPrimitives.PearsonCorrelation<long, int, double>(signed, [3, 1, 2]), 1e-14);
        Assert.Equal(1.0, SpanPrimitives.PearsonCorrelation<ulong, int, double>(unsigned, [3, 1, 2]), 1e-14);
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
        var summary = SpanPrimitives.Describe<double>([first, second]);

        Assert.Equal(mean, summary.Mean, Math.Abs(mean) * 1e-15);
        Assert.Equal(standardDeviation, summary.StandardDeviation, standardDeviation * 1e-15);
    }

    private static void AssertRounded<T>(T[] x, T[] y)
        where T : struct, IFloatingPointIeee754<T>
    {
        var wide = Array.ConvertAll(x, double.CreateChecked);
        var summary = SpanPrimitives.Describe<T>(x);

        Assert.Equal(T.CreateChecked(SpanPrimitives.Skewness<double>(wide)), SpanPrimitives.Skewness<T>(x));
        Assert.Equal(T.CreateChecked(SpanPrimitives.Kurtosis<double>(wide)), SpanPrimitives.Kurtosis<T>(x));
        Assert.Equal(
            T.CreateChecked(SpanPrimitives.PopulationSkewness<double>(wide)), SpanPrimitives.PopulationSkewness<T>(x));
        Assert.Equal(
            T.CreateChecked(SpanPrimitives.PopulationKurtosis<double>(wide)), SpanPrimitives.PopulationKurtosis<T>(x));
        Assert.Equal(
            T.CreateChecked(SpanPrimitives.PearsonCorrelation<T, T, double>(x, y)),
            SpanPrimitives.PearsonCorrelation<T>(x, y));
        Assert.Equal(T.CreateChecked(SpanPrimitives.Mean<double>(wide)), summary.Mean);
        Assert.Equal(T.CreateChecked(SpanPrimitives.StandardDeviation<double>(wide)), summary.StandardDeviation);
        Assert.True(T.IsFinite(summary.Mean + summary.StandardDeviation + summary.Skewness + summary.Kurtosis));
    }

    private static void AssertNoShape(double[] values)
    {
        Assert.True(double.IsNaN(SpanPrimitives.Skewness<double>(values)));
        Assert.True(double.IsNaN(SpanPrimitives.PopulationSkewness<double>(values)));
        Assert.True(double.IsNaN(SpanPrimitives.Kurtosis<double>(values)));
        Assert.True(double.IsNaN(SpanPrimitives.PopulationKurtosis<double>(values)));
    }
}
