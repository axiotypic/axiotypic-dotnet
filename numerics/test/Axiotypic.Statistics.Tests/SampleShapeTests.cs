// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

public sealed class SampleShapeTests
{
    private static readonly JsonElement s_spread = ReferenceFile.Load("spread.json").GetProperty("cases");

    // In the order of R's types 1 to 9.
    private static readonly QuantileMethod[] s_methods =
    [
        QuantileMethod.InvertedCdf,
        QuantileMethod.AveragedInvertedCdf,
        QuantileMethod.ClosestObservation,
        QuantileMethod.InterpolatedInvertedCdf,
        QuantileMethod.Hazen,
        QuantileMethod.Weibull,
        QuantileMethod.Linear,
        QuantileMethod.MedianUnbiased,
        QuantileMethod.NormalUnbiased,
    ];

    public static TheoryData<string> SpreadCases => ReferenceFile.Names(s_spread);

    [Theory]
    [MemberData(nameof(SpreadCases))]
    public void MedianAbsoluteDeviation_MatchesR(string name)
    {
        var reference = ReferenceFile.Find(s_spread, name);
        var sample = ReferenceFile.Doubles(reference.GetProperty("sample"));
        Assert.Equal(reference.GetProperty("mad").GetDouble(), SampleShape.MedianAbsoluteDeviation(sample), 5e-13);
        Assert.Equal(
            reference.GetProperty("scaledMad").GetDouble(),
            SampleShape.MedianAbsoluteDeviation(sample, matchNormal: true),
            5e-13);
    }

    [Theory]
    [MemberData(nameof(SpreadCases))]
    public void InterquartileRange_MatchesEachTypeInR(string name)
    {
        var reference = ReferenceFile.Find(s_spread, name);
        var sample = ReferenceFile.Doubles(reference.GetProperty("sample"));
        var ranges = ReferenceFile.Doubles(reference.GetProperty("interquartileRanges"));
        Assert.Equal(s_methods.Length, ranges.Length);

        for (var i = 0; i < ranges.Length; i++)
        {
            Assert.Equal(ranges[i], SampleShape.InterquartileRange(sample, s_methods[i]), 5e-13);
        }

        // R's default is type 7.
        Assert.Equal(ranges[6], SampleShape.InterquartileRange(sample), 5e-13);
    }

    [Fact]
    public void MedianAbsoluteDeviation_KeepsAHalfStepInTheCenter()
    {
        // At 2^52 the spacing is one. The center is 1.5 steps above the first value, so the distances
        // are 1.5, 0.5, 0.5 and 2.5 steps. Rounding the center first would give a deviation of 1.5.
        const double start = 1L << 52;
        Assert.Equal(1.0, SampleShape.MedianAbsoluteDeviation([start, start + 1, start + 2, start + 4]));
        Assert.Equal(double.Epsilon, SampleShape.MedianAbsoluteDeviation(
            [0.0, double.Epsilon, 2 * double.Epsilon, 4 * double.Epsilon]));
        Assert.Equal(double.MaxValue, SampleShape.MedianAbsoluteDeviation([double.MinValue, double.MaxValue]));
    }

    [Fact]
    public void MedianAbsoluteDeviation_ScalesBeforeRoundingAHalfStepToZero()
    {
        // Each distance is half a step. Scaling by about 1.48 brings it closer to one step than to zero.
        double[] values = [0, double.Epsilon];
        Assert.Equal(0.0, SampleShape.MedianAbsoluteDeviation(values));
        Assert.Equal(double.Epsilon, SampleShape.MedianAbsoluteDeviation(values, matchNormal: true));
    }

    [Fact]
    public void InterquartileRange_KeepsFractionsOfAStep()
    {
        // At 2^52 the quartiles lie between neighboring doubles, a quarter and three quarters along the gap.
        const double start = 1L << 52;
        Assert.Equal(0.5, SampleShape.InterquartileRange([start, start + 1]));
        Assert.Equal(0.5, SampleShape.InterquartileRange([-start - 1, -start]));
        Assert.Equal(0.5, SampleShape.InterquartileRange([start, start, start + 1]));
        Assert.Equal(double.Epsilon, SampleShape.InterquartileRange([0.0, double.Epsilon, 2 * double.Epsilon]));
        Assert.Equal(double.MaxValue, SampleShape.InterquartileRange([double.MinValue, double.MaxValue]));
    }

    [Fact]
    public void MedianAbsoluteDeviation_OfSmallSamples()
    {
        // The median is 3, and the distances from it are 2, 1, 0, 1 and 97.
        Assert.Equal(1.0, SampleShape.MedianAbsoluteDeviation([100, 1, 3, 2, 4]));

        // The median is 2.5, and the distances from it are 1.5, 0.5, 0.5 and 7.5.
        Assert.Equal(1.0, SampleShape.MedianAbsoluteDeviation([1, 2, 3, 10]));
        Assert.Equal(0.0, SampleShape.MedianAbsoluteDeviation([5, 5, 5, 80]));
        Assert.Equal(0.0, SampleShape.MedianAbsoluteDeviation([5]));
    }

    [Fact]
    public void MedianAbsoluteDeviation_StaysInRangeWhenADistanceDoesNot()
    {
        // The median is minus the largest double, and the distance to the last value is twice as long.
        const double largest = double.MaxValue;
        Assert.Equal(0.0, SampleShape.MedianAbsoluteDeviation([-largest, -largest, -largest, largest]));
        Assert.Equal(largest, SampleShape.MedianAbsoluteDeviation([-largest, 0.0, largest]));
        Assert.Equal(1.0, SampleShape.MedianAbsoluteDeviation([1.0, 2.0, double.PositiveInfinity]));
    }

    [Fact]
    public void Spread_OfAMissingOrInfiniteMiddle_IsNaN()
    {
        Assert.Equal(double.NaN, SampleShape.MedianAbsoluteDeviation([1.0, double.NaN, 3.0]));
        Assert.Equal(double.NaN, SampleShape.MedianAbsoluteDeviation([double.PositiveInfinity]));
        Assert.Equal(double.NaN, SampleShape.MedianAbsoluteDeviation([double.NegativeInfinity, double.PositiveInfinity]));
        Assert.Equal(double.NaN, SampleShape.InterquartileRange([1.0, double.NaN, 3.0]));
        Assert.Equal(double.NaN, SampleShape.InterquartileRange(Series.Create<NaInt<int>>([1, NaInt<int>.Na])));
        Assert.Equal(double.NaN, SampleShape.InterquartileRange([double.PositiveInfinity]));
    }

    [Fact]
    public void QuantileDots_MatchEveryOtherCutForEveryMethod()
    {
        double[] sample = [4, 1, 9, 7, 4, 0, 2, 8, 7, 6];
        foreach (var method in s_methods)
        {
            var cuts = new double[9];
            Stats.Quantiles<double>(sample, cuts, method);
            Assert.Equal([cuts[0], cuts[2], cuts[4], cuts[6], cuts[8]], SampleShape.QuantileDots(sample, 5, method));
        }
    }

    [Fact]
    public void QuantileDots_AreTheMiddlesOfEqualShares()
    {
        // The probabilities are 1/8, 3/8, 5/8 and 7/8, at positions 3/8, 9/8, 15/8 and 21/8 from the first value.
        Assert.Equal([1.375, 2.125, 2.875, 3.625], SampleShape.QuantileDots([4, 1, 3, 2], 4));
        Assert.Equal([2.5], SampleShape.QuantileDots([4, 1, 3, 2], 1));
        Assert.Equal([6.0, 6.0, 6.0], SampleShape.QuantileDots([6], 3));
    }

    [Fact]
    public void QuantileDots_WithInvertedCdf_AreValuesOfTheSample()
    {
        Assert.Equal([1.0, 1.0, 1.0, 5.0], SampleShape.QuantileDots([1, 5, 1, 1], 4, QuantileMethod.InvertedCdf));

        // Each dot stands for two values. The first of the two has a cumulative share equal to the middle of the dot's
        // share. In double precision, 0.07 times 100 rounds to more than 7 and would give the next value.
        var dots = SampleShape.QuantileDots(Enumerable.Range(1, 100).ToArray(), 50, QuantileMethod.InvertedCdf);
        Assert.Equal(Enumerable.Range(0, 50).Select(i => (2.0 * i) + 1.0), dots);
    }

    [Fact]
    public void QuantileDots_CountTheShareAboveALimit()
    {
        // Of these 1,000 values, 15% are above 850, and so are 3 dots of 20.
        var dots = SampleShape.QuantileDots(Enumerable.Range(1, 1_000).ToArray(), 20);
        Assert.Equal(3, dots.Count(dot => dot > 850));
        Assert.Equal(dots.Order(), dots);
    }

    [Fact]
    public void QuantileDots_OfAMissingValue_AreNaN()
    {
        Assert.Equal([double.NaN, double.NaN], SampleShape.QuantileDots([1.0, double.NaN, 2.0], 2));
    }

    [Fact]
    public void BinEdges_PutAWholeNumberInTheMiddle()
    {
        double[] expected = [1.5, 2.5, 3.5, 4.5, 5.5];
        Assert.Equal(expected, SampleShape.BinEdges([5, 2, 3, 3]));
        Assert.Equal(expected, SampleShape.BinEdges([5.0, 2.0, 3.0]));
        Assert.Equal(expected, SampleShape.BinEdges([5.0m, 2.00m, 3m]));
        Assert.Equal(expected, SampleShape.BinEdges<NaInt<int>>([5, 2, 3]));
        Assert.Equal([-1.5, -0.5, 0.5], SampleShape.BinEdges([-1, 0]));
        Assert.Equal([6.5, 7.5], SampleShape.BinEdges([7, 7]));
    }

    [Fact]
    public void BinEdges_OfAWideRangeOfWholeNumbers_StayOnHalves()
    {
        Assert.Equal(1_001, SampleShape.BinEdges([0, 999]).Length);

        // Two values need two bins. The 1,001 whole numbers from 0 to 1,000 then need a width of 501.
        Assert.Equal([-0.5, 500.5, 1_001.5], SampleShape.BinEdges([0, 1_000]));
    }

    [Fact]
    public void BinEdges_FollowTheRuleThatGivesMoreBins()
    {
        // Sturges gives log2(4) + 1 = 3 bins. The IQR is 4.125 - 1.125 = 3, so Freedman and Diaconis give 1.59.
        Assert.Equal([0.0, 2.0, 4.0, 6.0], SampleShape.BinEdges([0.0, 1.5, 3.5, 6.0]));

        // Of 64 values, 31 are 1.5 and 31 are 2.5. The IQR is 1, so the bins are 2 × 1 / ∛64 = 0.5 wide. Sturges gives
        // only 7 bins, and 2√64 is 16.
        Assert.Equal(EqualParts(5.0, 10), SampleShape.BinEdges(Sample(31, 5.0)));

        // The same rule asks for 200 bins here, which is more than 2√64.
        Assert.Equal(EqualParts(100.0, 16), SampleShape.BinEdges(Sample(31, 100.0)));

        // The IQR is 0, so there are 2√16 = 8 bins. Sturges gives only 5.
        Assert.Equal(EqualParts(4.0, 8), SampleShape.BinEdges([0.0, .. Enumerable.Repeat(1.5, 14), 4.0]));

        static double[] EqualParts(double last, int bins)
        {
            return [.. Enumerable.Range(0, bins + 1).Select(i => last * i / bins)];
        }
    }

    [Fact]
    public void BinEdges_UseTheUnroundedDistanceBetweenQuartiles()
    {
        // At 2^52 the spacing is one. The quartiles are 1.75 and 3.25 above the first value,
        // so a range of six needs four bins. Rounding first gives an IQR of one and six bins.
        const double start = 1L << 52;
        double[] sample = [start, start + 1, start + 2, start + 2, start + 2, start + 3, start + 4, start + 6];
        Assert.Equal(5, SampleShape.BinEdges(sample).Length);
    }

    [Fact]
    public void BinEdges_AreAtMostAThousandBins()
    {
        // For 300,002 values, 2√n is 1,095.
        var edges = SampleShape.BinEdges(Sample(150_000, 1e300));
        Assert.Equal(1_001, edges.Length);
        Assert.Equal(1e300, edges[^1]);
    }

    [Fact]
    public void BinEdges_OfOneValue_AreOneBinAroundIt()
    {
        Assert.Equal([-0.25, 0.75], SampleShape.BinEdges([0.25]));
        Assert.Equal([-0.25, 0.75], SampleShape.BinEdges([0.25m, 0.25m, 0.25m]));
    }

    [Fact]
    public void BinEdges_OfDecimals_MoveAnEndOnlyToHoldAValue()
    {
        // A double holds each of these ends exactly.
        Assert.Equal([0.0, 2.0, 4.0, 6.0], SampleShape.BinEdges([0.0m, 1.5m, 3.5m, 6.0m]));
        Assert.Equal([-0.5, 0.375, 1.25], SampleShape.BinEdges([1.25m, -0.500m]));
        Assert.Equal([-0.5, 0.375, 1.25], SampleShape.BinEdges([(Decimal64)1.25m, (Decimal64)(-0.5m)]));

        // The double nearest to 0.1 is above it, and the one nearest to 0.3 is below it.
        Assert.Equal(Math.BitDecrement(0.1), SampleShape.BinEdges([0.1m, 1.5m])[0]);
        Assert.Equal(0.1, SampleShape.BinEdges([-1.5m, 0.1m])[^1]);
        Assert.Equal(0.3, SampleShape.BinEdges([0.3m, 1.5m])[0]);
        Assert.Equal(Math.BitIncrement(0.3), SampleShape.BinEdges([-1.5m, 0.3m])[^1]);

        // Two values round to 0.5, and only one of them is 0.5.
        const decimal below = 0.4999999999999999999999999999m;
        Assert.Equal(Math.BitDecrement(0.5), SampleShape.BinEdges([0.5m, below, 2.25m])[0]);
        Assert.Equal(Math.BitDecrement(0.5), SampleShape.BinEdges([below, 0.5m, 2.25m])[0]);
        Assert.Equal(Math.BitIncrement(-0.5), SampleShape.BinEdges([-0.5m, -below, -2.25m])[^1]);
    }

    [Fact]
    public void BinEdges_HoldEveryValue()
    {
        const double largest = double.MaxValue;
        const long whole = 1L << 53;
        CheckEdges([-largest, 0.5, largest], v => v);
        CheckEdges([largest], v => v);
        CheckEdges([-largest], v => v);
        CheckEdges([1e300, 2e300], v => v);
        CheckEdges([1.0, Math.BitIncrement(1.0)], v => v);
        CheckEdges([0.0, double.Epsilon], v => v);
        CheckEdges([(1L << 51) - 1, -(1L << 51) + 1], v => v);

        // The nearest double to 2⁵³ + 1 lies below it. At long.MaxValue the nearest double lies above.
        CheckEdges([whole + 1], v => v);
        CheckEdges([whole - 1, whole + 1], v => v);
        CheckEdges([long.MinValue, long.MaxValue], v => v);
        CheckEdges([decimal.MinValue, 0.1m, decimal.MaxValue], v => v);

        var random = new Philox(6881);
        for (var i = 0; i < 2_000; i++)
        {
            var sample = new decimal[1 + random.NextInt32(6)];
            var scale = (byte)random.NextInt32(29);
            foreach (ref var value in sample.AsSpan())
            {
                value = new decimal((int)random.NextUInt32(), (int)random.NextUInt32(), (int)random.NextUInt32(),
                    random.NextInt32(2) == 0, scale);
            }

            CheckEdges(sample, v => v);
            CheckEdges(Array.ConvertAll(sample, v => (double)v), v => v);
            CheckEdges(Array.ConvertAll(sample, v => (float)v), v => (double)v);
        }

        static void CheckEdges<T>(T[] sample, Func<T, ExactFraction> convert)
            where T : struct, INumberBase<T>
        {
            var edges = SampleShape.BinEdges(sample);
            Assert.InRange(edges.Length, 2, 1_001);
            Assert.All(edges, edge => Assert.True(double.IsFinite(edge)));
            Assert.All(edges.Zip(edges.Skip(1)), pair => Assert.True(pair.First < pair.Second));

            foreach (var value in sample)
            {
                var exact = convert(value);
                Assert.True(exact.CompareTo(edges[0]) >= 0, $"{value} is below the first edge, {edges[0]:R}.");
                Assert.True(exact.CompareTo(edges[^1]) <= 0, $"{value} is above the last edge, {edges[^1]:R}.");
            }
        }
    }

    [Fact]
    public void BinEdges_NeedFiniteValues()
    {
        foreach (var value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Assert.Throws<NumericsArgumentException>(() => SampleShape.BinEdges([1.0, value]));
        }

        Assert.Throws<NumericsArgumentException>(() => SampleShape.BinEdges(Series.Create<NaInt<int>>([1, NaInt<int>.Na])));
        Assert.Throws<NumericsArgumentException>(() => SampleShape.BinEdges([BigInteger.One << 1100]));
    }

    [Fact]
    public void SeriesAndTensors_GiveTheSameResults()
    {
        double[] sample = [4, 1.5, 9, 4, 2];
        var original = sample.ToArray();
        var series = Series.Create(sample);
        var tensor = new ReadOnlyTensorSpan<double>([4, 0, 1.5, 0, 9, 0, 4, 0, 2], [5], [2]);

        var deviation = SampleShape.MedianAbsoluteDeviation(sample, matchNormal: true);
        Assert.Equal(deviation, SampleShape.MedianAbsoluteDeviation(series, matchNormal: true));
        Assert.Equal(deviation, SampleShape.MedianAbsoluteDeviation(tensor, matchNormal: true));

        var range = SampleShape.InterquartileRange(sample, QuantileMethod.Weibull);
        Assert.Equal(range, SampleShape.InterquartileRange(series, QuantileMethod.Weibull));
        Assert.Equal(range, SampleShape.InterquartileRange(tensor, QuantileMethod.Weibull));

        var dots = SampleShape.QuantileDots(sample, 3, QuantileMethod.Weibull);
        Assert.Equal(dots, SampleShape.QuantileDots(series, 3, QuantileMethod.Weibull));
        Assert.Equal(dots, SampleShape.QuantileDots(tensor, 3, QuantileMethod.Weibull));

        var edges = SampleShape.BinEdges(sample);
        Assert.Equal(edges, SampleShape.BinEdges(series));
        Assert.Equal(edges, SampleShape.BinEdges(tensor));
        Assert.Equal(original, sample);
    }

    [Fact]
    public void Spread_PreservesUnitGapsBetweenLargeIntegers()
    {
        long[] sample = [long.MaxValue - 1, long.MaxValue];
        Assert.Equal(0.5, SampleShape.InterquartileRange(sample));
        Assert.Equal(0.5, SampleShape.MedianAbsoluteDeviation(sample));
    }

    [Fact]
    public void Spread_KeepsTheMiddleValuesApartDespiteAnOutlier()
    {
        // Apart from the outlier, consecutive values are one unit apart. The quartiles are two units apart,
        // and the distances from the median are 0, 1, 1, 2 and the distance to the outlier.
        const long high = long.MaxValue;
        const ulong top = ulong.MaxValue;
        const decimal low = decimal.MinValue;
        Check<long>([long.MinValue, high, high - 1, high - 3, high - 2]);
        Check<ulong>([top - 2, top - 1, top, 0, top - 3]);
        Check<decimal>([low, low + 3, low + 1, low + 2, decimal.MaxValue]);

        static void Check<T>(T[] values)
            where T : struct, INumberBase<T>
        {
            Assert.Equal(2.0, SampleShape.InterquartileRange(values));
            Assert.Equal(1.0, SampleShape.MedianAbsoluteDeviation(values));
        }
    }

    [Fact]
    public void TensorArgumentsAreCheckedBeforeReadingABroadcastSample()
    {
        static ReadOnlyTensorSpan<double> Sample() => new((double[])[1], [int.MaxValue], [0]);
        static ReadOnlyTensorSpan<double> Weights() => new((double[])[1], [1]);
        const QuantileMethod Unknown = (QuantileMethod)99;
        Assert.Throws<ArgumentOutOfRangeException>("method", () => SampleShape.InterquartileRange(Sample(), Unknown));
        Assert.Throws<ArgumentOutOfRangeException>("count", () => SampleShape.QuantileDots(Sample(), 0));
        Assert.Throws<NumericsArgumentException>("weights", () => EmpiricalDistribution.Create(Sample(), Weights()));
        Assert.Throws<NumericsArgumentException>("weights", () => KernelDensity.Estimate(Sample(), Weights()));
        Assert.Throws<ArgumentOutOfRangeException>("options",
            () => KernelDensity.Estimate(Sample(), new KernelDensityOptions { PointCount = 0 }));
    }

    [Fact]
    public void InvalidArguments_AreRejected()
    {
        double[] sample = [1, 2];
        const QuantileMethod unknown = (QuantileMethod)9;
        Assert.Throws<EmptySequenceException>(() => SampleShape.MedianAbsoluteDeviation(Array.Empty<double>()));
        Assert.Throws<EmptySequenceException>(() => SampleShape.InterquartileRange(Array.Empty<double>()));
        Assert.Throws<EmptySequenceException>(() => SampleShape.QuantileDots(Array.Empty<double>(), 2));
        Assert.Throws<EmptySequenceException>(() => SampleShape.BinEdges(Array.Empty<double>()));

        Assert.Throws<ArgumentNullException>(() => SampleShape.MedianAbsoluteDeviation((IReadOnlySeries<double>)null!));
        Assert.Throws<ArgumentNullException>(() => SampleShape.InterquartileRange((IReadOnlySeries<double>)null!));
        Assert.Throws<ArgumentNullException>(() => SampleShape.QuantileDots((IReadOnlySeries<double>)null!, 2));
        Assert.Throws<ArgumentNullException>(() => SampleShape.BinEdges((IReadOnlySeries<double>)null!));

        Assert.Throws<ArgumentOutOfRangeException>(() => SampleShape.InterquartileRange(sample, unknown));
        Assert.Throws<ArgumentOutOfRangeException>(() => SampleShape.QuantileDots(sample, 2, unknown));
        Assert.Throws<ArgumentOutOfRangeException>(() => SampleShape.QuantileDots(sample, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => SampleShape.QuantileDots(sample, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => SampleShape.QuantileDots(sample, int.MaxValue));
    }

    /// <summary>Makes a sample of 0, a number of values of 1.5, as many of 2.5, and a last value.</summary>
    private static double[] Sample(int count, double last)
    {
        return [0.0, .. Enumerable.Repeat(1.5, count), .. Enumerable.Repeat(2.5, count), last];
    }
}
