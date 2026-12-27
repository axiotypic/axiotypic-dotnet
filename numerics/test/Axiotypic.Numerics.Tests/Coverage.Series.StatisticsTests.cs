// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// The statistics, through the series layer and the span layer, for the overload that keeps the
/// element type and the overload that accumulates in <c>TResult</c>.
/// </summary>
public sealed class SeriesStatisticsCoverageTests
{
    private const double Tolerance = 1e-12;

    // -------- Mean --------

    [Fact]
    public void Mean_SeriesAndSpan()
    {
        double[] values = [1.5, 2.5, 4.0, 8.0];

        Assert.Equal(4.0, Series.Create(values).Mean());
        Assert.Equal(4.0, Series.Create(values).AsReadOnly().Mean());
        Assert.Equal(4.0, Series.Create(values).Mean<double, double>());
        Assert.Equal(4.0, SpanPrimitives.Mean<double>(values));
        Assert.Equal(4.0, SpanPrimitives.Mean<double, double>(values));
        Assert.Equal(4.0f, SpanPrimitives.Mean<double, float>(values));
    }

    [Fact]
    public void Mean_OfIntegers_TruncatesUnlessTheResultTypeIsWider()
    {
        int[] values = [1, 2, 3, 4];

        Assert.Equal(2, Series.Create(values).Mean());
        Assert.Equal(2.5, Series.Create(values).Mean<int, double>());
        Assert.Equal(2, SpanPrimitives.Mean<int>(values));
        Assert.Equal(2.5, SpanPrimitives.Mean<int, double>(values));
        Assert.Equal(2.5m, SpanPrimitives.Mean<int, decimal>(values));
    }

    [Fact]
    public void Mean_OfASingleElement_IsThatElement()
    {
        Assert.Equal(7.25, Series.Create([7.25]).Mean());
        Assert.Equal(7, SpanPrimitives.Mean<int>([7]));
    }

    [Fact]
    public void Mean_WithNaN_IsNaN()
    {
        double[] values = [1.0, double.NaN, 3.0];

        Assert.True(double.IsNaN(Series.Create(values).Mean()));
        Assert.True(double.IsNaN(SpanPrimitives.Mean<double>(values)));
        Assert.True(float.IsNaN(Series.Create(values).Mean<double, float>()));
    }

    [Fact]
    public void Mean_OfNothing_Throws()
    {
        var empty = Series.Create<int>(0);

        _ = Assert.Throws<EmptySequenceException>(() => empty.Mean());
        _ = Assert.Throws<EmptySequenceException>(() => empty.Mean<int, double>());
        _ = Assert.Throws<EmptySequenceException>(() => SpanPrimitives.Mean<int>([]));
        _ = Assert.Throws<EmptySequenceException>(() => SpanPrimitives.Mean<int, double>([]));
    }

    [Fact]
    public void Mean_ChecksOverflowOfTheSum()
    {
        int[] values = [int.MaxValue, int.MaxValue];

        _ = Assert.Throws<OverflowException>(() => Series.Create(values).Mean());
        _ = Assert.Throws<OverflowException>(() => SpanPrimitives.Mean<int>(values));
        Assert.Equal(int.MaxValue, Series.Create(values).Mean<int, long>());
        Assert.Equal(int.MaxValue, SpanPrimitives.Mean<int, long>(values));
    }

    // -------- Geometric mean --------

    [Fact]
    public void GeometricMean_SeriesAndSpan()
    {
        // (1 * 2 * 4 * 8) ^ (1/4) = 64 ^ 0.25 = 2 * sqrt(2)
        double[] values = [1.0, 2.0, 4.0, 8.0];
        var expected = 2.0 * Math.Sqrt(2.0);

        Assert.Equal(expected, Series.Create(values).GeometricMean(), Tolerance);
        Assert.Equal(expected, Series.Create(values).AsReadOnly().GeometricMean(), Tolerance);
        Assert.Equal(expected, SpanPrimitives.GeometricMean<double>(values), Tolerance);
        Assert.Equal((float)expected, SpanPrimitives.GeometricMean<float>([1.0f, 2.0f, 4.0f, 8.0f]), 1e-5f);
    }

    [Fact]
    public void GeometricMean_OfIntegers_NeedsAFloatingPointResult()
    {
        // (3 * 9 * 27) ^ (1/3) = 9
        int[] values = [3, 9, 27];

        Assert.Equal(9.0, Series.Create(values).GeometricMean<int, double>(), Tolerance);
        Assert.Equal(9.0, SpanPrimitives.GeometricMean<int, double>(values), Tolerance);
    }

    [Fact]
    public void GeometricMean_EdgeValues()
    {
        Assert.Equal(5.0, Series.Create([5.0]).GeometricMean(), Tolerance);
        Assert.Equal(0.0, Series.Create([4.0, 0.0, 9.0]).GeometricMean());
        Assert.True(double.IsNaN(Series.Create([4.0, -1.0]).GeometricMean()));
        Assert.True(double.IsNaN(Series.Create([4.0, double.NaN]).GeometricMean()));
        Assert.True(double.IsNaN(SpanPrimitives.GeometricMean<double>([double.NaN])));
    }

    [Fact]
    public void GeometricMean_DoesNotOverflowWhereTheProductWould()
    {
        double[] values = [1e200, 1e200, 1e200];
        Assert.Equal(1.0, Series.Create(values).GeometricMean() / 1e200, 1e-9);
    }

    [Fact]
    public void GeometricMean_OfNothing_Throws()
    {
        _ = Assert.Throws<EmptySequenceException>(() => Series.Create<double>(0).GeometricMean());
        _ = Assert.Throws<EmptySequenceException>(() => Series.Create<int>(0).GeometricMean<int, double>());
        _ = Assert.Throws<EmptySequenceException>(() => SpanPrimitives.GeometricMean<double>([]));
        _ = Assert.Throws<EmptySequenceException>(() => SpanPrimitives.GeometricMean<int, double>([]));
    }

    // -------- Harmonic mean --------

    [Fact]
    public void HarmonicMean_SeriesAndSpan()
    {
        // 3 / (1/1 + 1/2 + 1/4) = 12/7
        double[] values = [1.0, 2.0, 4.0];
        var expected = 12.0 / 7.0;

        Assert.Equal(expected, Series.Create(values).HarmonicMean(), Tolerance);
        Assert.Equal(expected, Series.Create(values).AsReadOnly().HarmonicMean(), Tolerance);
        Assert.Equal(expected, SpanPrimitives.HarmonicMean<double>(values), Tolerance);
        Assert.Equal(12m / 7m, SpanPrimitives.HarmonicMean<decimal>([1m, 2m, 4m]), 20);
    }

    [Fact]
    public void HarmonicMean_OfIntegers_NeedsAFloatingPointResult()
    {
        int[] values = [1, 2, 4];

        Assert.Equal(12.0 / 7.0, Series.Create(values).HarmonicMean<int, double>(), Tolerance);
        Assert.Equal(12.0 / 7.0, SpanPrimitives.HarmonicMean<int, double>(values), Tolerance);
    }

    [Fact]
    public void HarmonicMean_EdgeValues()
    {
        Assert.Equal(5.0, Series.Create([5.0]).HarmonicMean(), Tolerance);
        Assert.Equal(0.0, Series.Create([4.0, 0.0]).HarmonicMean());
        Assert.True(double.IsNaN(Series.Create([4.0, double.NaN]).HarmonicMean()));
    }

    [Fact]
    public void HarmonicMean_OfNothing_Throws()
    {
        _ = Assert.Throws<EmptySequenceException>(() => Series.Create<double>(0).HarmonicMean());
        _ = Assert.Throws<EmptySequenceException>(() => Series.Create<int>(0).HarmonicMean<int, double>());
        _ = Assert.Throws<EmptySequenceException>(() => SpanPrimitives.HarmonicMean<double>([]));
        _ = Assert.Throws<EmptySequenceException>(() => SpanPrimitives.HarmonicMean<int, double>([]));
    }

    // -------- Median --------

    [Theory]
    [InlineData(MedianMethod.MeanOfMiddleTwo)]
    [InlineData(MedianMethod.SmallerOfMiddleTwo)]
    [InlineData(MedianMethod.LargerOfMiddleTwo)]
    public void Median_OfAnOddCount_IsTheMiddleValue_ForEveryMethod(MedianMethod method)
    {
        int[] values = [9, 1, 5, 3, 7];

        Assert.Equal(5, Series.Create(values).Median(method));
        Assert.Equal(5.0, Series.Create(values).Median<int, double>(method));
        Assert.Equal(5, SpanPrimitives.Median<int>(values, method));
        Assert.Equal(5.0, SpanPrimitives.Median<int, double>(values, method));
    }

    [Theory]
    [InlineData(MedianMethod.MeanOfMiddleTwo, 3, 3.0)]
    [InlineData(MedianMethod.SmallerOfMiddleTwo, 2, 2.0)]
    [InlineData(MedianMethod.LargerOfMiddleTwo, 4, 4.0)]
    public void Median_OfAnEvenCount_FollowsTheMethod(MedianMethod method, int expected, double expectedReal)
    {
        // Sorted: 1, 2, 4, 9. The middle two are 2 and 4.
        int[] values = [9, 2, 1, 4];

        Assert.Equal(expected, Series.Create(values).Median(method));
        Assert.Equal(expected, Series.Create(values).AsReadOnly().Median(method));
        Assert.Equal(expectedReal, Series.Create(values).Median<int, double>(method));
        Assert.Equal(expected, SpanPrimitives.Median<int>(values, method));
        Assert.Equal(expectedReal, SpanPrimitives.Median<int, double>(values, method));
    }

    [Fact]
    public void Median_DefaultsToTheMeanOfTheMiddleTwo()
    {
        double[] values = [4.0, 1.0, 3.0, 2.0];

        Assert.Equal(2.5, Series.Create(values).Median());
        Assert.Equal(2.5, SpanPrimitives.Median<double>(values));
        Assert.Equal(2.5f, Series.Create(values).Median<double, float>());
    }

    [Fact]
    public void Median_MeanOfTwoIntegers_TruncatesTowardZero()
    {
        Assert.Equal(2, SpanPrimitives.Median<int>([2, 3]));
        Assert.Equal(4, SpanPrimitives.Median<int>([3, 6]));
        Assert.Equal(6, SpanPrimitives.Median<int>([5, 7]));
        Assert.Equal(-2, SpanPrimitives.Median<int>([-2, -3]));
        Assert.Equal(0, SpanPrimitives.Median<int>([-3, 4]));
        Assert.Equal(-1, SpanPrimitives.Median<int>([-4, 2]));
        Assert.Equal(2.5, SpanPrimitives.Median<int, double>([2, 3]));
        Assert.Equal(0.5, SpanPrimitives.Median<int, double>([-3, 4]));
    }

    [Fact]
    public void Median_OfTiedMiddleValues_IsThatValue_ForEveryMethod()
    {
        int[] values = [3, 2, 2, 1];

        Assert.Equal(2, Series.Create(values).Median(MedianMethod.MeanOfMiddleTwo));
        Assert.Equal(2, Series.Create(values).Median(MedianMethod.SmallerOfMiddleTwo));
        Assert.Equal(2, Series.Create(values).Median(MedianMethod.LargerOfMiddleTwo));
    }

    [Fact]
    public void Median_MeanOfTwoLargeValues_DoesNotOverflow()
    {
        Assert.Equal(int.MaxValue - 1, Series.Create([int.MaxValue, int.MaxValue - 2]).Median());
        Assert.Equal(int.MinValue + 1, Series.Create([int.MinValue, int.MinValue + 2]).Median());
        Assert.Equal(double.MaxValue, Series.Create([double.MaxValue, double.MaxValue]).Median());
        Assert.Equal(-double.MaxValue, SpanPrimitives.Median<double>([-double.MaxValue, -double.MaxValue]));
        Assert.Equal(0.0, SpanPrimitives.Median<double>([-double.MaxValue, double.MaxValue]));

        Assert.Equal(1.5m, SpanPrimitives.Median<decimal>([1m, 2m]));
        Assert.Equal(decimal.MaxValue - 1m, SpanPrimitives.Median<decimal>([decimal.MaxValue, decimal.MaxValue - 2m]));
        Assert.Equal(decimal.MinValue + 1m, SpanPrimitives.Median<decimal>([decimal.MinValue, decimal.MinValue + 2m]));
        Assert.Equal(0m, SpanPrimitives.Median<decimal>([decimal.MinValue, decimal.MaxValue]));
    }

    [Fact]
    public void Median_OfTwoLongDecimals_IsNotOutsideThem()
    {
        // The sum of each pair has one digit more than the type holds.
        AssertMedian<decimal>("7.3333333333333333333333333333", "7.3333333333333333333333333333", "7.3333333333333333333333333333");
        AssertMedian<decimal>("-7.1428571428571428571428571429", "-7.1428571428571428571428571427", "-7.1428571428571428571428571428");
        AssertDecimalFloatingPoint<Decimal32>("9.99999");
        AssertDecimalFloatingPoint<Decimal64>("9.99999999999999");
        AssertDecimalFloatingPoint<Decimal128>("9.99999999999999999999999999999999");

        // The formula for finite values would subtract these.
        Assert.Equal(
            Decimal64.PositiveInfinity,
            SpanPrimitives.Median<Decimal64>([Decimal64.PositiveInfinity, Decimal64.PositiveInfinity]));

        static void AssertDecimalFloatingPoint<T>(string start)
            where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
        {
            AssertBoth(start + "9", start + "9", start + "9");
            AssertBoth(start + "7", start + "9", start + "8");
            AssertBoth("-" + start + "9", "-" + start + "7", "-" + start + "8");
            Assert.Equal(T.MaxValue, SpanPrimitives.Median<T>([T.MaxValue, T.MaxValue]));

            static void AssertBoth(string lower, string upper, string expected)
            {
                AssertMedian<T>(lower, upper, expected);
                AssertMedian<NaFloat<T>>(lower, upper, expected);
                Assert.Equal(Parse<T>(expected), SpanPrimitives.Quantile<T>([Parse<T>(lower), Parse<T>(upper)], 0.5));
            }
        }

        static void AssertMedian<T>(string lower, string upper, string expected)
            where T : struct, INumber<T>
        {
            Assert.Equal(Parse<T>(expected), SpanPrimitives.Median<T>([Parse<T>(lower), Parse<T>(upper)]));
        }

        static T Parse<T>(string text)
            where T : struct, INumber<T>
        {
            return T.Parse(text, CultureInfo.InvariantCulture);
        }
    }

    [Fact]
    public void Median_OfASingleElement_IsThatElement()
    {
        Assert.Equal(7, Series.Create([7]).Median());
        Assert.Equal(7.0, Series.Create([7]).Median<int, double>(MedianMethod.LargerOfMiddleTwo));
        Assert.Equal(7, SpanPrimitives.Median<int>([7], MedianMethod.SmallerOfMiddleTwo));
    }

    [Fact]
    public void Median_WithNaN_IsNaN()
    {
        double[] values = [3.0, double.NaN, 1.0, 2.0];

        Assert.True(double.IsNaN(Series.Create(values).Median()));
        Assert.True(float.IsNaN(Series.Create(values).Median<double, float>()));
        Assert.True(double.IsNaN(SpanPrimitives.Median<double>(values)));
        Assert.True(double.IsNaN(SpanPrimitives.Median<double, double, Comparer<double>>(values, Comparer<double>.Default)));
    }

    [Fact]
    public void Median_OfNothing_Throws()
    {
        _ = Assert.Throws<EmptySequenceException>(() => Series.Create<int>(0).Median());
        _ = Assert.Throws<EmptySequenceException>(() => Series.Create<int>(0).Median<int, double>());
        _ = Assert.Throws<EmptySequenceException>(() => SpanPrimitives.Median<int>([]));
        _ = Assert.Throws<EmptySequenceException>(() => SpanPrimitives.Median<int, double>([]));
        _ = Assert.Throws<EmptySequenceException>(
            () => SpanPrimitives.Median<int, int, Comparer<int>>([], Comparer<int>.Default));
    }

    [Fact]
    public void Median_RejectsAnUndefinedMethod()
    {
        var undefined = (MedianMethod)99;
        int[] values = [1, 2, 3, 4];

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Series.Create(values).Median(undefined));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Series.Create(values).Median<int, double>(undefined));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => SpanPrimitives.Median<int>(values, undefined));
        _ = Assert.Throws<ArgumentOutOfRangeException>(
            () => SpanPrimitives.Median<int, int, Comparer<int>>(values, Comparer<int>.Default, undefined));
    }

    [Fact]
    public void Median_SeriesAndReadOnlySpanForms_LeaveTheInputUnchanged()
    {
        int[] values = [9, 2, 1, 4, 7, 3];
        int[] original = [.. values];
        var series = Series.Create(values);

        _ = series.Median();
        _ = series.Median<int, double>(MedianMethod.LargerOfMiddleTwo);
        _ = SpanPrimitives.Median<int>(values);
        _ = SpanPrimitives.Median<int, double>(values);

        Assert.Equal(original, values);
        Assert.Equal(original, series.ToArray());
    }

    [Fact]
    public void Median_ComparerForm_SortsTheCallersSpan()
    {
        int[] values = [9, 2, 1, 4, 7];

        var median = SpanPrimitives.Median<int, int, Comparer<int>>(values, Comparer<int>.Default);

        Assert.Equal(4, median);
        Assert.Equal([1, 2, 4, 7, 9], values);
    }

    [Fact]
    public void Median_ComparerForm_SortsBySuppliedComparer()
    {
        int[] values = [9, 2, 1, 4];
        var descending = Comparer<int>.Create(static (a, b) => b.CompareTo(a));

        var median = SpanPrimitives.Median<int, double, Comparer<int>>(values, descending);

        Assert.Equal(3.0, median);
        Assert.Equal([9, 4, 2, 1], values);
    }

    [Fact]
    public void Median_ComparerForm_RejectsANullComparer()
    {
        int[] values = [1, 2, 3];
        _ = Assert.Throws<ArgumentNullException>(
            () => SpanPrimitives.Median<int, int, IComparer<int>>(values, null!));
    }

    // -------- Mode --------

    [Fact]
    public void Mode_IsTheMostFrequentValue()
    {
        int[] values = [1, 2, 2, 3, 3, 3, 4];

        Assert.Equal(3, Series.Create(values).Mode());
        Assert.Equal(3, Series.Create(values).AsReadOnly().Mode());
        Assert.Equal(3.0, Series.Create(values).Mode<int, double>());
        Assert.Equal(3, SpanPrimitives.Mode<int>(values));
        Assert.Equal(3L, SpanPrimitives.Mode<int, long>(values));
    }

    [Fact]
    public void Mode_OfATie_IsTheValueThatReachesTheCountFirst()
    {
        // 2 reaches a count of two at index 2; 1 reaches it at index 3.
        Assert.Equal(2, Series.Create([1, 2, 2, 1]).Mode());
        Assert.Equal(1, Series.Create([1, 2, 1, 2]).Mode());
        Assert.Equal(2.0, SpanPrimitives.Mode<int, double>([1, 2, 2, 1]));
    }

    [Fact]
    public void Mode_OfDistinctValues_IsTheFirst()
    {
        Assert.Equal(8, Series.Create([8, 3, 5]).Mode());
        Assert.Equal(8.5, Series.Create([8.5]).Mode());
    }

    [Fact]
    public void Mode_OfAnyNaN_IsNaN()
    {
        Assert.True(double.IsNaN(Series.Create([1.0, double.NaN, double.NaN]).Mode()));
        Assert.True(double.IsNaN(Series.Create([1.0, double.NaN, 1.0]).Mode()));
    }

    [Fact]
    public void Mode_OfNothing_Throws()
    {
        _ = Assert.Throws<EmptySequenceException>(() => Series.Create<int>(0).Mode());
        _ = Assert.Throws<EmptySequenceException>(() => Series.Create<int>(0).Mode<int, double>());
        _ = Assert.Throws<EmptySequenceException>(() => SpanPrimitives.Mode<int>([]));
        _ = Assert.Throws<EmptySequenceException>(() => SpanPrimitives.Mode<int, double>([]));
    }

    [Fact]
    public void Mode_ChecksTheConversionToTheResultType()
    {
        _ = Assert.Throws<OverflowException>(() => Series.Create([300, 300, 1]).Mode<int, byte>());
    }

    // -------- Quantiles --------

    [Fact]
    public void Quantiles_Series_DefaultsToQuartiles_AndLeavesTheSeriesUnchanged()
    {
        double[] values = [5.0, 1.0, 4.0, 2.0, 3.0];
        var series = Series.Create(values);

        var quartiles = series.Quantiles();

        Assert.Equal([2.0, 3.0, 4.0], quartiles);
        Assert.Equal([5.0, 1.0, 4.0, 2.0, 3.0], series.ToArray());
        Assert.Equal([2.0, 3.0, 4.0], series.AsReadOnly().Quantiles(4));
    }

    [Fact]
    public void Quantiles_Series_ReturnsNMinusOneCutPoints()
    {
        var series = Series.Create([1.0, 2.0, 3.0, 4.0, 5.0, 6.0, 7.0, 8.0, 9.0]);

        Assert.Equal([5.0], series.Quantiles(2));
        Assert.Equal([1.0, 2.0, 3.0, 4.0, 5.0, 6.0, 7.0, 8.0, 9.0], series.Quantiles(10, QuantileMethod.Weibull));
        Assert.Equal(99, series.Quantiles(100).Length);
    }

    [Fact]
    public void Quantiles_Series_ReturnsANewArrayEachTime()
    {
        var series = Series.Create([1.0, 2.0, 3.0, 4.0, 5.0]);

        var first = series.Quantiles();
        var second = series.Quantiles();
        first[0] = -1.0;

        Assert.NotSame(first, second);
        Assert.Equal([2.0, 3.0, 4.0], second);
        Assert.Equal([2.0, 3.0, 4.0], series.Quantiles());
    }

    [Fact]
    public void Quantiles_PositionsOutsideTheSample_AreClampedToItsEnds()
    {
        // Weibull positions: with two elements the first quartile sits before the first element and the third after the last.
        Assert.Equal([1.0, 1.5, 2.0], Series.Create([2.0, 1.0]).Quantiles(4, QuantileMethod.Weibull));
        Assert.Equal([7.0, 7.0, 7.0], Series.Create([7.0]).Quantiles(4, QuantileMethod.Weibull));

        var deciles = new double[9];
        SpanPrimitives.Quantiles([10.0, 20.0], deciles, QuantileMethod.Weibull);
        double[] rounded = [.. deciles.Select(d => Math.Round(d, 9))];
        Assert.Equal([10.0, 10.0, 10.0, 12.0, 15.0, 18.0, 20.0, 20.0, 20.0], rounded);
    }

    [Fact]
    public void Quantiles_BetweenEqualNeighbors_IsThatValue()
    {
        // Sorted: 2, 2, 2, 5. The cut points sit at 1.75, 2.5 and 3.25 (one-based).
        Assert.Equal([2.0, 2.0, 2.75], Series.Create([5.0, 2.0, 2.0, 2.0]).Quantiles());
    }

    [Fact]
    public void Quantiles_Float()
    {
        Assert.Equal([2.0f, 3.0f, 4.0f], Series.Create([5.0f, 1.0f, 4.0f, 2.0f, 3.0f]).Quantiles());

        var destination = new float[1];
        SpanPrimitives.Quantiles([4.0f, 1.0f], destination);
        Assert.Equal([2.5f], destination);
    }

    [Fact]
    public void Quantiles_WithNaN_AreAllNaN()
    {
        var quartiles = Series.Create([1.0, double.NaN, 3.0]).Quantiles();

        Assert.Equal(3, quartiles.Length);
        Assert.All(quartiles, q => Assert.True(double.IsNaN(q)));
    }

    [Fact]
    public void Quantiles_Series_RejectsBadArguments()
    {
        var series = Series.Create([1.0, 2.0, 3.0]);
        IReadOnlySeries<double> none = null!;

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => series.Quantiles(1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => series.Quantiles(0));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => series.Quantiles(-4));
        _ = Assert.Throws<ArgumentNullException>(() => none.Quantiles());
        _ = Assert.Throws<EmptySequenceException>(() => Series.Create<double>(0).Quantiles());
    }

    // -------- Variance and standard deviation --------

    [Fact]
    public void Variance_SeriesAndSpan()
    {
        // Mean 3, squared deviations sum to 10: sample variance 10/4, population variance 10/5.
        double[] values = [1.0, 2.0, 3.0, 4.0, 5.0];
        var series = Series.Create(values);

        Assert.Equal(2.5, series.Variance());
        Assert.Equal(2.5, series.AsReadOnly().Variance());
        Assert.Equal(2.5, series.Variance<double, double>());
        Assert.Equal(2.5, SpanPrimitives.Variance<double>(values));
        Assert.Equal(2.5f, SpanPrimitives.Variance<double, float>(values));

        Assert.Equal(2.0, series.PopulationVariance());
        Assert.Equal(2.0, series.AsReadOnly().PopulationVariance());
        Assert.Equal(2.0, series.PopulationVariance<double, double>());
        Assert.Equal(2.0, SpanPrimitives.PopulationVariance<double>(values));
        Assert.Equal(2.0f, SpanPrimitives.PopulationVariance<double, float>(values));
    }

    [Fact]
    public void StandardDeviation_SeriesAndSpan()
    {
        double[] values = [1.0, 2.0, 3.0, 4.0, 5.0];
        var series = Series.Create(values);

        Assert.Equal(Math.Sqrt(2.5), series.StandardDeviation(), Tolerance);
        Assert.Equal(Math.Sqrt(2.5), series.AsReadOnly().StandardDeviation(), Tolerance);
        Assert.Equal(Math.Sqrt(2.5), series.StandardDeviation<double, double>(), Tolerance);
        Assert.Equal(Math.Sqrt(2.5), SpanPrimitives.StandardDeviation<double>(values), Tolerance);
        Assert.Equal(MathF.Sqrt(2.5f), SpanPrimitives.StandardDeviation<double, float>(values), 1e-6f);

        Assert.Equal(Math.Sqrt(2.0), series.PopulationStandardDeviation(), Tolerance);
        Assert.Equal(Math.Sqrt(2.0), series.AsReadOnly().PopulationStandardDeviation(), Tolerance);
        Assert.Equal(Math.Sqrt(2.0), series.PopulationStandardDeviation<double, double>(), Tolerance);
        Assert.Equal(Math.Sqrt(2.0), SpanPrimitives.PopulationStandardDeviation<double>(values), Tolerance);
    }

    [Fact]
    public void PopulationStatistics_OfAKnownSample()
    {
        // The textbook sample: mean 5, population variance 4, population standard deviation 2.
        int[] values = [2, 4, 4, 4, 5, 5, 7, 9];
        var series = Series.Create(values);

        Assert.Equal(4, series.PopulationVariance());
        Assert.Equal(4.0, series.PopulationVariance<int, double>());
        Assert.Equal(2.0, series.PopulationStandardDeviation<int, double>(), Tolerance);
        Assert.Equal(32.0 / 7.0, series.Variance<int, double>(), Tolerance);
        Assert.Equal(Math.Sqrt(32.0 / 7.0), series.StandardDeviation<int, double>(), Tolerance);
        Assert.Equal(2.0, SpanPrimitives.PopulationStandardDeviation<int, double>(values), Tolerance);
        Assert.Equal(Math.Sqrt(32.0 / 7.0), SpanPrimitives.StandardDeviation<int, double>(values), Tolerance);
    }

    [Fact]
    public void Variance_OfIntegers_KeepsFractionsOnlyInAWiderResultType()
    {
        int[] values = [1, 2, 3, 4, 5];

        Assert.Equal(2, Series.Create(values).Variance());
        Assert.Equal(2.5, Series.Create(values).Variance<int, double>());
        Assert.Equal(2, SpanPrimitives.Variance<int>(values));
        Assert.Equal(2.5, SpanPrimitives.Variance<int, double>(values));
    }

    [Fact]
    public void Variance_UsesASuppliedMean()
    {
        // About a mean of 0 the squared deviations sum to 55.
        double[] values = [1.0, 2.0, 3.0, 4.0, 5.0];
        var series = Series.Create(values);

        Assert.Equal(13.75, series.Variance(0.0));
        Assert.Equal(13.75, series.Variance<double, double>(0.0));
        Assert.Equal(13.75, SpanPrimitives.Variance<double>(values, 0.0));
        Assert.Equal(2.5, series.Variance(3.0));

        Assert.Equal(11.0, series.PopulationVariance(0.0));
        Assert.Equal(11.0, series.PopulationVariance<double, double>(0.0));
        Assert.Equal(11.0, SpanPrimitives.PopulationVariance<double>(values, 0.0));
        Assert.Equal(2.0, series.PopulationVariance(3.0));

        Assert.Equal(13.75, Series.Create([1, 2, 3, 4, 5]).Variance<int, double>(0));
        Assert.Equal(11.0, Series.Create([1, 2, 3, 4, 5]).PopulationVariance<int, double>(0));
    }

    [Fact]
    public void Variance_OfIdenticalValues_IsZero()
    {
        var series = Series.Create([4.0, 4.0, 4.0]);

        Assert.Equal(0.0, series.Variance());
        Assert.Equal(0.0, series.PopulationVariance());
        Assert.Equal(0.0, series.StandardDeviation());
        Assert.Equal(0.0, series.PopulationStandardDeviation());
    }

    [Fact]
    public void Variance_WithNaN_IsNaN()
    {
        var series = Series.Create([1.0, double.NaN, 3.0]);

        Assert.True(double.IsNaN(series.Variance()));
        Assert.True(double.IsNaN(series.PopulationVariance()));
        Assert.True(double.IsNaN(series.StandardDeviation()));
        Assert.True(double.IsNaN(series.PopulationStandardDeviation()));
    }

    [Fact]
    public void SampleStatistics_NeedTwoElements()
    {
        var empty = Series.Create<double>(0);
        var single = Series.Create([4.0]);

        _ = Assert.Throws<NumericsArgumentException>(() => empty.Variance());
        _ = Assert.Throws<NumericsArgumentException>(() => single.Variance());
        _ = Assert.Throws<NumericsArgumentException>(() => single.Variance<double, float>());
        _ = Assert.Throws<NumericsArgumentException>(() => single.Variance(4.0));
        _ = Assert.Throws<NumericsArgumentException>(() => empty.StandardDeviation());
        _ = Assert.Throws<NumericsArgumentException>(() => single.StandardDeviation());
        _ = Assert.Throws<NumericsArgumentException>(() => single.StandardDeviation<double, float>());
        _ = Assert.Throws<NumericsArgumentException>(() => SpanPrimitives.Variance<double>([]));
        _ = Assert.Throws<NumericsArgumentException>(() => SpanPrimitives.Variance<double>([4.0]));
        _ = Assert.Throws<NumericsArgumentException>(() => SpanPrimitives.Variance<int, double>([4]));
        _ = Assert.Throws<NumericsArgumentException>(() => SpanPrimitives.StandardDeviation<double>([4.0]));
    }

    [Fact]
    public void PopulationStatistics_NeedOneElement()
    {
        var empty = Series.Create<double>(0);
        var single = Series.Create([4.0]);

        Assert.Equal(0.0, single.PopulationVariance());
        Assert.Equal(0.0, single.PopulationStandardDeviation());
        Assert.Equal(0.0, SpanPrimitives.PopulationVariance<double>([4.0]));

        _ = Assert.Throws<EmptySequenceException>(() => empty.PopulationVariance());
        _ = Assert.Throws<EmptySequenceException>(() => empty.PopulationVariance<double, float>());
        _ = Assert.Throws<EmptySequenceException>(() => empty.PopulationStandardDeviation());
        _ = Assert.Throws<EmptySequenceException>(() => empty.PopulationStandardDeviation<double, float>());
        _ = Assert.Throws<EmptySequenceException>(() => SpanPrimitives.PopulationVariance<double>([]));
        _ = Assert.Throws<EmptySequenceException>(() => SpanPrimitives.PopulationStandardDeviation<double>([]));
    }

    [Fact]
    public void Variance_ChecksTheConversionToTheResultType()
    {
        long[] values = [long.MaxValue, 0L];

        _ = Assert.Throws<OverflowException>(() => Series.Create(values).Variance<long, int>());
        _ = Assert.Throws<OverflowException>(() => Series.Create(values).PopulationVariance<long, int>());
        _ = Assert.Throws<OverflowException>(() => SpanPrimitives.Variance<long, int>(values));
        _ = Assert.Throws<OverflowException>(() => SpanPrimitives.PopulationVariance<long, int>(values, 0L));
        _ = Assert.Throws<OverflowException>(() => SpanPrimitives.Variance<long, int>([1L, 2L], long.MaxValue));
    }

    // -------- SumChecked --------

    [Fact]
    public void SumChecked_SeriesAndSpan()
    {
        int[] values = [2, 200, 2000, 20000];

        Assert.Equal(22202, Series.Create(values).SumChecked());
        Assert.Equal(22202, Series.Create(values).AsReadOnly().SumChecked());
        Assert.Equal(22202L, Series.Create(values).SumChecked<int, long>());
        Assert.Equal(22202.0, Series.Create(values).SumChecked<int, double>());
        Assert.Equal(22202, SpanPrimitives.SumChecked<int>(values));
        Assert.Equal(22202L, SpanPrimitives.SumChecked<int, long>(values));
    }

    [Fact]
    public void SumChecked_OfNothing_IsZero()
    {
        Assert.Equal(0, Series.Create<int>(0).SumChecked());
        Assert.Equal(0.0, Series.Create<int>(0).SumChecked<int, double>());
        Assert.Equal(0, SpanPrimitives.SumChecked<int>([]));
        Assert.Equal(0.0, SpanPrimitives.SumChecked<double>([], SummationCompensation.None));
        Assert.Equal(0.0, SpanPrimitives.SumChecked<double>([], SummationCompensation.Pairwise));
        Assert.Equal(0.0, SpanPrimitives.SumChecked<double>([], SummationCompensation.KahanBabushka));
        Assert.Equal(0.0, Series.Create<double>(0).SumChecked<double, double>(SummationCompensation.KahanBabushkaNeumaier));
    }

    [Fact]
    public void SumChecked_ThrowsWhereSumWraps()
    {
        short[] values = [2, 200, 4000, 30000];

        _ = Assert.Throws<OverflowException>(() => Series.Create(values).SumChecked());
        _ = Assert.Throws<OverflowException>(() => SpanPrimitives.SumChecked<short>(values));
        _ = Assert.Throws<OverflowException>(() => Series.Create([int.MaxValue, 1]).SumChecked());
        _ = Assert.Throws<OverflowException>(() => Series.Create([int.MinValue, -1]).SumChecked());

        // A wider result type has room.
        Assert.Equal(34202, Series.Create(values).SumChecked<short, int>());
        Assert.Equal(34202, SpanPrimitives.SumChecked<short, int>(values));
    }

    [Fact]
    public void SumChecked_ChecksTheConversionToTheResultType()
    {
        _ = Assert.Throws<OverflowException>(() => Series.Create([1, 300]).SumChecked<int, byte>());
        _ = Assert.Throws<OverflowException>(() => Series.Create([1, -1]).SumChecked<int, uint>());
        _ = Assert.Throws<OverflowException>(() => SpanPrimitives.SumChecked<double, int>([1.0, double.NaN]));
    }

    [Fact]
    public void SumChecked_FloatingPoint_OverflowsToInfinity_AndPropagatesNaN()
    {
        Assert.Equal(double.PositiveInfinity, Series.Create([double.MaxValue, double.MaxValue]).SumChecked());
        Assert.True(double.IsNaN(Series.Create([1.0, double.NaN]).SumChecked()));
        Assert.True(double.IsNaN(Series.Create([1.0f, float.NaN]).SumChecked<float, double>()));
    }

    [Theory]
    [InlineData(SummationCompensation.None)]
    [InlineData(SummationCompensation.Pairwise)]
    [InlineData(SummationCompensation.KahanBabushka)]
    [InlineData(SummationCompensation.KahanBabushkaNeumaier)]
    public void SumChecked_EveryCompensation_SumsExactlyRepresentableValues(SummationCompensation summation)
    {
        double[] values = [1.5, 2.5, 3.0, -0.5, 8.0];
        float[] floats = [1.5f, 2.5f, 3.0f, -0.5f, 8.0f];

        Assert.Equal(14.5, SpanPrimitives.SumChecked<double>(values, summation));
        Assert.Equal(14.5, SpanPrimitives.SumChecked<double, double>(values, summation));
        Assert.Equal(14.5, SpanPrimitives.SumChecked<float, double>(floats, summation));
        Assert.Equal(14.5f, SpanPrimitives.SumChecked<double, float>(values, summation));
        Assert.Equal(14.5, Series.Create(values).SumChecked<double, double>(summation));
        Assert.Equal(14.5, Series.Create(floats).AsReadOnly().SumChecked<float, double>(summation));
    }

    [Theory]
    [InlineData(SummationCompensation.Pairwise)]
    [InlineData(SummationCompensation.KahanBabushka)]
    [InlineData(SummationCompensation.KahanBabushkaNeumaier)]
    public void SumChecked_Compensated_KeepsSmallTermsThatSequentialAdditionLoses(SummationCompensation summation)
    {
        // Each small term is under half a unit in the last place of 1.0, so adding them one at a
        // time leaves 1.0. Their true sum, 3e-16, rounds to the next double above 1.0.
        double[] values = [1.0, 1e-16, 1e-16, 1e-16];
        var sequential = 0.0;
        foreach (var value in values)
        {
            sequential += value;
        }

        Assert.Equal(1.0, sequential);
        Assert.Equal(Math.BitIncrement(1.0), SpanPrimitives.SumChecked<double>(values, summation));
        Assert.Equal(Math.BitIncrement(1.0), Series.Create(values).SumChecked<double, double>(summation));
    }

    [Fact]
    public void SumChecked_Neumaier_RecoversATermLostToCancellation_WhereKahanDoesNot()
    {
        double[] values = [1e100, 1.0, -1e100];

        Assert.Equal(1.0, SpanPrimitives.SumChecked<double>(values, SummationCompensation.KahanBabushkaNeumaier));
        Assert.Equal(0.0, SpanPrimitives.SumChecked<double>(values, SummationCompensation.KahanBabushka));
        Assert.Equal(1.0, Series.Create(values).SumChecked<double, double>(SummationCompensation.KahanBabushkaNeumaier));
    }

    [Theory]
    [InlineData(SummationCompensation.None)]
    [InlineData(SummationCompensation.Pairwise)]
    [InlineData(SummationCompensation.KahanBabushka)]
    [InlineData(SummationCompensation.KahanBabushkaNeumaier)]
    public void SumChecked_EveryCompensation_HandlesNonFiniteValues(SummationCompensation summation)
    {
        Assert.Equal(double.PositiveInfinity, SpanPrimitives.SumChecked<double>([double.MaxValue, double.MaxValue], summation));
        Assert.Equal(double.PositiveInfinity, SpanPrimitives.SumChecked<double>([1.0, double.PositiveInfinity, 2.0], summation));
        Assert.Equal(double.NegativeInfinity, SpanPrimitives.SumChecked<double>([double.NegativeInfinity, 1.0], summation));
        Assert.True(double.IsNaN(SpanPrimitives.SumChecked<double>([1.0, double.NaN, 2.0], summation)));
        Assert.True(double.IsNaN(
            SpanPrimitives.SumChecked<double>([double.PositiveInfinity, double.NegativeInfinity], summation)));
    }

    [Theory]
    [InlineData(SummationCompensation.None)]
    [InlineData(SummationCompensation.Pairwise)]
    [InlineData(SummationCompensation.KahanBabushka)]
    [InlineData(SummationCompensation.KahanBabushkaNeumaier)]
    public void SumChecked_EveryCompensation_NeverMakesNaNFromFiniteValues(SummationCompensation summation)
    {
        // One running sum for each vector lane overflows in both directions here.
        double[] alternating = [.. Enumerable.Range(0, 64).Select(i => i % 2 == 0 ? 1e308 : -1e308)];
        float[] narrow = [.. alternating.Select(value => value > 0 ? 3e38f : -3e38f)];

        Assert.Equal(0.0, SpanPrimitives.SumChecked<double>(alternating, summation));
        Assert.Equal(0.0f, SpanPrimitives.SumChecked<float>(narrow, summation));
        Assert.Equal(0.0, Series.Create(alternating).SumChecked<double, double>(summation));
        Assert.Equal(0.0, Sequence.SumChecked<double>(alternating, summation));
        Assert.Equal(0.0, Sequence.SumChecked<double>(alternating.Select(value => value), summation));

        // Two blocks of a pairwise sum overflow in opposite directions, although the running sum does not.
        Assert.Equal(
            0.0,
            SpanPrimitives.SumChecked<double>([-1e308, 0, 1e308, 1e308, 0, 0, -1e308, -1e308, 1e308, 0, 0, 0], summation));

        // The sum from left to right overflows here and stays infinite. The other two are added again.
        var sum = SpanPrimitives.SumChecked<double>([1e308, 1e308, -1e308, -1e308], summation);
        Assert.Equal(summation is SummationCompensation.None or SummationCompensation.Pairwise ? 0.0 : double.PositiveInfinity, sum);
    }

    [Fact]
    public void Sum_OpposingFiniteBlocksCancelInBinaryAndDecimalFloatingPoint()
    {
        Check<Half>();
        Check<BFloat16>();
        Check<float>();
        Check<double>();
        Check<Decimal32>();
        Check<Decimal64>();
        Check<Decimal128>();

        static void Check<T>() where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
        {
            // The first pair and the second pair overflow with opposite signs.
            T[] values = [T.MaxValue, T.MaxValue, -T.MaxValue, -T.MaxValue, T.One];
            Assert.Equal(T.Zero, SpanPrimitives.SumChecked<T>(values.AsSpan(0, 4), SummationCompensation.None));
            Assert.Equal(T.One, SpanPrimitives.SumChecked<T>(values, SummationCompensation.Pairwise));
            Assert.Equal(T.One, Sequence.SumChecked(values.Select(x => x), SummationCompensation.Pairwise));

            values[2] = T.NegativeInfinity;
            Assert.Equal(T.NegativeInfinity, SpanPrimitives.SumChecked<T>(values, SummationCompensation.Pairwise));
            values[3] = T.PositiveInfinity;
            Assert.True(T.IsNaN(SpanPrimitives.SumChecked<T>(values, SummationCompensation.Pairwise)));
        }
    }

    [Fact]
    public void Sum_WideDecimalsCanRecoverAfterSeveralOverflowsOfEitherSign()
    {
        Check<Decimal64>();
        Check<Decimal128>();

        static void Check<T>() where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
        {
            foreach (var m in new[] { T.MaxValue, T.MinValue })
            {
                T[] values = [m, m, m, -m, -m, -m, T.One];
                Assert.Equal(T.CopySign(T.PositiveInfinity, m),
                    SpanPrimitives.SumChecked<T>(values.AsSpan(0, 3), SummationCompensation.Pairwise));
                Assert.Equal(m, SpanPrimitives.SumChecked<T>(values.AsSpan(0, 5), SummationCompensation.Pairwise));
                Assert.Equal(T.One, SpanPrimitives.SumChecked<T>(values, SummationCompensation.Pairwise));
            }
        }
    }

    [Fact]
    public void Sum_SeriesRecoverFromIntermediateOverflowAndStillPropagateMissingValues()
    {
        Check<Half>();
        Check<float>();
        Check<double>();

        static void Check<T>() where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
        {
            var max = T.MaxValue;
            Assert.Equal(max, Series.Create([max, max, -max]).Sum());
            var series = Series.Create<NaFloat<T>>([max, max, -max]);
            Assert.Equal(new NaFloat<T>(max), series.Sum());
            series[2] = NaFloat<T>.Na;
            Assert.True(series.Sum().IsNa);
        }
    }

    [Fact]
    public void Sum_ThatOverflowsOnTheWay_HasTheValueOrSignOfTheExactSum()
    {
        const double M = double.MaxValue;

        // The sum from left to right stays at -infinity, but the exact sums are 3M and 2e308.
        AssertSum(double.PositiveInfinity, [-M, 0, -M, M, M, M, M, M]);
        AssertSum(double.NegativeInfinity, [M, 0, M, -M, -M, -M, -M, -M]);
        AssertSum(double.PositiveInfinity, [0, 0, 0, -1e308, -1e308, 0, 1e308, 1e308, 1e308, 1e308]);

        // Some blocks overflow, but the sum fits.
        AssertSum(1e308, [-1e308, 0, 1e308, 1e308]);
        AssertSum(-1e308, [1e308, 1e308, 1e308, -1e308, -1e308, -1e308, -1e308, 0]);

        AssertSum(double.NaN, [M, M, double.PositiveInfinity, double.NegativeInfinity]);
        AssertSum(double.NaN, [M, M, double.NaN, -M]);

        // The sum from left to right passes the largest double before it meets the infinity. Which parts a tensor sum
        // adds depends on the hardware, so try the infinity at each position.
        for (var i = 2; i < 64; i++)
        {
            var values = new double[64];
            values[0] = values[1] = M;
            values[i] = double.NegativeInfinity;
            AssertSum(double.NegativeInfinity, values);
        }

        static void AssertSum(double expected, double[] values)
        {
            Assert.Equal(expected, Series.Create(values).Sum());
            Assert.Equal(expected, SpanPrimitives.SumChecked<double>(values, SummationCompensation.None));
            Assert.Equal(expected, SpanPrimitives.SumChecked<double>(values, SummationCompensation.Pairwise));
            Assert.Equal(expected, Sequence.SumChecked<double>(values.Select(x => x), SummationCompensation.Pairwise));

            float[] narrow = [.. values.Select(x => (float)(x / (M / float.MaxValue)))];
            Assert.Equal((float)(expected / (M / float.MaxValue)), Series.Create(narrow).Sum(), 1e32f);
            Assert.Equal(
                (float)(expected / (M / float.MaxValue)),
                SpanPrimitives.SumChecked<float>(narrow, SummationCompensation.Pairwise),
                1e32f);
        }
    }

    [Fact]
    public void SumChecked_RejectsAnUndefinedCompensation()
    {
        var undefined = (SummationCompensation)99;
        double[] values = [1.0, 2.0];

        var error = Assert.Throws<ArgumentOutOfRangeException>(
            () => SpanPrimitives.SumChecked<double>(values, undefined));
        Assert.Equal("summation", error.ParamName);
        Assert.Equal(undefined, error.ActualValue);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => SpanPrimitives.SumChecked<double, float>(values, undefined));
        _ = Assert.Throws<ArgumentOutOfRangeException>(
            () => Series.Create(values).SumChecked<double, double>(undefined));
    }

    // -------- Null series --------

    [Fact]
    public void EveryStatistic_RejectsANullSeries()
    {
        IReadOnlySeries<double> none = null!;
        IReadOnlySeries<int> noInts = null!;

        Action[] calls =
        [
            () => _ = none.Mean(),
            () => _ = noInts.Mean<int, double>(),
            () => _ = none.GeometricMean(),
            () => _ = noInts.GeometricMean<int, double>(),
            () => _ = none.HarmonicMean(),
            () => _ = noInts.HarmonicMean<int, double>(),
            () => _ = none.Median(),
            () => _ = noInts.Median<int, double>(),
            () => _ = none.Mode(),
            () => _ = noInts.Mode<int, double>(),
            () => _ = none.Variance(),
            () => _ = noInts.Variance<int, double>(),
            () => _ = none.PopulationVariance(),
            () => _ = noInts.PopulationVariance<int, double>(),
            () => _ = none.StandardDeviation(),
            () => _ = noInts.StandardDeviation<int, double>(),
            () => _ = none.PopulationStandardDeviation(),
            () => _ = noInts.PopulationStandardDeviation<int, double>(),
            () => _ = none.SumChecked(),
            () => _ = noInts.SumChecked<int, double>(),
            () => _ = none.SumChecked<double, double>(SummationCompensation.Pairwise),
        ];

        Assert.All(calls, call => Assert.Throws<ArgumentNullException>(call));
    }
}
