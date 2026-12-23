// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public sealed class SeriesChangesTests
{
    private const double Missing = double.NaN;

    [Fact]
    public void Changes_KeepTheLengthAndName()
    {
        var series = Series.Create([10.0, 11, 22], "income");

        AssertSeries([Missing, 10, 11], series.Lag(1));
        AssertSeries([Missing, Missing, 10], series.Lag(2));
        AssertSeries([Missing, 1, 11], series.Difference(1));
        AssertSeries([Missing, 0.1, 1], series.RelativeChange(1));
        AssertSeries([Missing, Missing, Missing], series.Lag(3));
        AssertSeries([Missing, Missing, Missing], series.Difference(int.MaxValue));

        static void AssertSeries(double[] expected, Series<double> actual)
        {
            Assert.Equal("income", actual.Name);
            Assert.Equal(expected, actual.ToArray());
        }
    }

    [Fact]
    public void Changes_AcrossAMissingValue_AreMissing()
    {
        var series = Series.Create([10, 20, Missing, 40]);

        Assert.Equal([Missing, 10, 20, Missing], series.Lag(1).ToArray());
        Assert.Equal([Missing, 10, Missing, Missing], series.Difference(1).ToArray());
        Assert.Equal([Missing, 1, Missing, Missing], series.RelativeChange(1).ToArray());
    }

    [Fact]
    public void Changes_AfterACompleteCalendar_DoNotCompareAprilWithFebruary()
    {
        DateTime[] dates = [new(2024, 1, 10), new(2024, 2, 20), new(2024, 4, 3)];
        var months = Resampler.Resample<double>(
            dates,
            [10, 20, 40],
            ResamplingFrequency.Monthly,
            ResamplingMethod.Sum,
            new() { EmptyPeriods = EmptyPeriods.Missing });

        var change = months.GetRequiredNamedSeriesWithElementType<double>("value").Difference(1);

        Assert.Equal([Missing, 10, Missing, Missing], change.ToArray());
    }

    [Fact]
    public void Changes_OfAnEmptySeries_AreEmpty()
    {
        Assert.Empty(Series.Create(Array.Empty<decimal>()).Lag(1).ToArray());
        Assert.Empty(Series.Create(Array.Empty<int>()).Difference(1).ToArray());
        Assert.Empty(Series.Create(Array.Empty<double>()).RelativeChange(1).ToArray());
    }

    [Fact]
    public void Changes_ToATypeWithoutAMissingValue_Throw()
    {
        var decimals = Series.Create([1m, 2m]);
        var integers = Series.Create([1, 2]);

        var error = Assert.Throws<OverflowException>(() => decimals.Lag(1));
        Assert.Equal(
            "The first row of a lag or change has no value, and Decimal cannot represent a missing one. Use a type that can, such as double or NaInt<T>.",
            error.Message);
        _ = Assert.Throws<OverflowException>(() => decimals.Difference(1));
        _ = Assert.Throws<OverflowException>(() => integers.Lag(1));
        _ = Assert.Throws<OverflowException>(() => integers.Difference(5));
        _ = Assert.Throws<OverflowException>(() => Series.Create([1.0, 2]).Lag<double, int>(1));
    }

    [Fact]
    public void Changes_ToAnotherType_HoldTheMissingValue()
    {
        var decimals = Series.Create([10m, 11m]);
        var integers = Series.Create([5, 3]);

        Assert.Equal([Missing, 10], decimals.Lag<decimal, double>(1).ToArray());
        Assert.Equal([Missing, 1], decimals.Difference<decimal, double>(1).ToArray());
        Assert.Equal([Missing, 0.1], decimals.RelativeChange<decimal, double>(1).ToArray());
        Assert.Equal([NaInt<int>.Na, 5], integers.Lag<int, NaInt<int>>(1).ToArray());
        Assert.Equal([NaInt<int>.Na, -2], integers.Difference<int, NaInt<int>>(1).ToArray());
        Assert.Equal([Missing, -0.4], integers.RelativeChange<int, double>(1).ToArray());
    }

    [Fact]
    public void Changes_OfNaInt_PropagateNa()
    {
        var na = NaInt<int>.Na;
        var series = Series.Create(new NaInt<int>[] { 5, na, 3, 9 });

        Assert.Equal([na, 5, na, 3], series.Lag(1).ToArray());
        Assert.Equal([na, na, na, 6], series.Difference(1).ToArray());
        Assert.Equal([Missing, Missing, Missing, 2], series.RelativeChange<NaInt<int>, double>(1).ToArray());
    }

    [Fact]
    public void Difference_ThatDoesNotFit_Throws()
    {
        _ = Assert.Throws<OverflowException>(() => Series.Create(new NaInt<uint>[] { 5, 3 }).Difference(1));
        Assert.Equal(
            [Missing, -2], Series.Create(new uint[] { 5, 3 }).Difference<uint, double>(1).ToArray());
    }

    [Fact]
    public void Changes_KeepTheDifferenceOfLargeIntegersAndDecimals()
    {
        // Neighbors above 2⁵³ convert to the same double.
        long[] integers = [(1L << 60) + 1, (1L << 60) + 2, 1L << 60];
        decimal[] decimals = [1e20m, 1e20m + 1];

        Assert.Equal([Missing, 1, -2], Series.Create(integers).Difference<long, double>(1).ToArray());
        Assert.Equal([Missing, 1], Series.Create(decimals).Difference<decimal, double>(1).ToArray());
        Assert.Equal(Math.ScaleB(1, -60), Series.Create(integers).RelativeChange<long, double>(1)[1]);
        Assert.Equal(1e-20, Series.Create(decimals).RelativeChange<decimal, double>(1)[1]);
    }

    [Fact]
    public void RelativeChange_FromZeroOrANegativeValue_FollowsTheDefinition()
    {
        var series = Series.Create([-10.0, 5, 0, 0, 3, 0, -3]);

        Assert.Equal(
            [Missing, -1.5, -1, Missing, double.PositiveInfinity, -1, double.NegativeInfinity],
            series.RelativeChange(1).ToArray());
    }

    [Fact]
    public void RelativeChange_OfExtremeOrInfiniteValues_DoesNotOverflow()
    {
        var series = Series.Create([-1.5e308, 1.5e308, double.PositiveInfinity]);

        Assert.Equal([Missing, -2, double.PositiveInfinity], series.RelativeChange(1).ToArray());
    }

    [Fact]
    public void RelativeChange_InANarrowType_RoundsOnce()
    {
        float[] values = [3, 4.1f];

        var expected = (float)(((double)values[1] - values[0]) / values[0]);

        Assert.Equal([float.NaN, expected], Series.Create(values).RelativeChange(1).ToArray());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Changes_WithoutAPositiveNumberOfRows_Throw(int rows)
    {
        var series = Series.Create([1.0, 2]);

        _ = Assert.Throws<ArgumentOutOfRangeException>(nameof(rows), () => series.Lag(rows));
        _ = Assert.Throws<ArgumentOutOfRangeException>(nameof(rows), () => series.Difference(rows));
        _ = Assert.Throws<ArgumentOutOfRangeException>(nameof(rows), () => series.RelativeChange(rows));
    }

    // -------- Rolling statistics --------

    [Fact]
    public void Rolling_KeepsTheLengthAndName()
    {
        var x = Series.Create([1.0, 2, 4, 8], "x");
        var y = Series.Create([-1.0, -2, -4, -8], "y");

        var variance = x.RollingVariance(2);
        var correlation = x.RollingCorrelation(y, 2);

        Assert.Equal("x", variance.Name);
        Assert.Equal("x", correlation.Name);
        Assert.Equal([Missing, 0.5, 2, 8], variance.ToArray());
        Assert.Equal([Missing, -1, -1, -1], correlation.ToArray());
        Assert.All(x.RollingVariance(5).ToArray(), v => Assert.True(double.IsNaN(v)));
        Assert.All(x.RollingCorrelation(y, int.MaxValue).ToArray(), v => Assert.True(double.IsNaN(v)));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(40)]
    public void Rolling_EqualsTheStatisticOfEachWindow(int window)
    {
        double[] x = [.. Enumerable.Range(0, 40).Select(i => 100 + (10 * Math.Sin(i)))];
        double[] y = [.. Enumerable.Range(0, 40).Select(i => i + (5 * Math.Cos(3 * i)))];

        var variance = Series.Create(x).RollingVariance(window);
        var correlation = Series.Create(x).RollingCorrelation(Series.Create(y), window);

        for (var row = window - 1; row < x.Length; row++)
        {
            var rows = (row - window + 1)..(row + 1);
            Assert.Equal(SpanPrimitives.Variance<double>(x.AsSpan(rows)), variance[row]);
            Assert.Equal(SpanPrimitives.PearsonCorrelation<double>(x.AsSpan(rows), y.AsSpan(rows)), correlation[row]);
        }
    }

    [Fact]
    public void Rolling_AfterALargeValueLeaves_HasNoErrorLeft()
    {
        var x = Series.Create([1e17, 1, 2, 3, 4]);

        Assert.Equal([1, 1], x.RollingVariance(3).ToArray()[3..]);
        Assert.Equal([1.0, 1.0], x.RollingCorrelation(x, 3).ToArray()[3..]);
    }

    [Fact]
    public void Rolling_WithAMissingInfiniteOrConstantWindow_FollowsTheWholeSampleRules()
    {
        var x = Series.Create([1, Missing, 2, 2, 5, double.PositiveInfinity, 1, 3]);
        var y = Series.Create([1.0, 2, 3, 4, 5, 6, 7, 8]);

        Assert.Equal([Missing, Missing, Missing, 0, 4.5, Missing, Missing, 2], x.RollingVariance(2).ToArray());
        Assert.Equal([Missing, Missing, Missing, Missing, 1, Missing, Missing, 1], x.RollingCorrelation(y, 2).ToArray());
    }

    [Fact]
    public void Rolling_OfOtherTypes_TakesAResultType()
    {
        var decimals = Series.Create([1m, 2m, 4m]);
        var integers = Series.Create(new NaInt<int>[] { 3, 2, NaInt<int>.Na });

        Assert.Equal([Missing, 0.5, 2], decimals.RollingVariance<decimal, double>(2).ToArray());
        Assert.Equal([Missing, 0.5, Missing], integers.RollingVariance<NaInt<int>, double>(2).ToArray());
        Assert.Equal(
            [Missing, -1, Missing], decimals.RollingCorrelation<decimal, NaInt<int>, double>(integers, 2).ToArray());
    }

    [Fact]
    public void Rolling_WithInvalidArguments_Throws()
    {
        var x = Series.Create([1.0, 2, 3]);

        _ = Assert.Throws<ArgumentOutOfRangeException>("window", () => x.RollingVariance(1));
        _ = Assert.Throws<ArgumentOutOfRangeException>("window", () => x.RollingCorrelation(x, 0));
        _ = Assert.Throws<NumericsArgumentException>(() => x.RollingCorrelation(Series.Create([1.0, 2]), 2));
        _ = Assert.Throws<ArgumentNullException>("series", () => ((Series<double>)null!).Lag(1));
        _ = Assert.Throws<ArgumentNullException>("series", () => ((Series<double>)null!).RollingVariance(2));
        _ = Assert.Throws<ArgumentNullException>("y", () => x.RollingCorrelation(null!, 2));
    }
}
