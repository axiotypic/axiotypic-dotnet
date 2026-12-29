// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>
/// The reductions the series layer keeps: <c>Sum</c>, <c>Max</c>, <c>Min</c>, <c>EqualsAll</c> and
/// <c>EqualsAny</c>.
/// </summary>
public sealed class SeriesReductionCoverageTests
{
    // -------- Sum --------

    [Fact]
    public void Sum_AddsTheElements()
    {
        Assert.Equal(22202, Series.Create([2, 200, 2000, 20000]).Sum());
        Assert.Equal(10.5, Series.Create([1.5, 2.0, 3.0, 4.0]).Sum());
        Assert.Equal(7.5f, Series.Create([1.5f, 2.0f, 4.0f]).Sum());
        Assert.Equal(6L, Series.Create([1L, 2L, 3L]).Sum());
    }

    [Fact]
    public void Sum_OfAnEmptySeries_IsZero()
    {
        Assert.Equal(0, Series.Create<int>(0).Sum());
        Assert.Equal(0.0, Series.Create<double>(0).Sum());
        Assert.Equal(0, ReadOnlySeries<int>.Empty.Sum());
    }

    [Fact]
    public void Sum_WithNaN_IsNaN()
    {
        Assert.True(double.IsNaN(Series.Create([1.0, double.NaN, 3.0]).Sum()));
        Assert.True(float.IsNaN(Series.Create([float.NaN]).Sum()));
    }

    [Fact]
    public void Sum_FloatingPointOverflow_IsInfinity()
    {
        Assert.Equal(double.PositiveInfinity, Series.Create([double.MaxValue, double.MaxValue]).Sum());
        Assert.Equal(float.NegativeInfinity, Series.Create([float.MinValue, float.MinValue]).Sum());
    }

    [Fact]
    public void Sum_Int16_WrapsOnOverflow()
    {
        // 34202 does not fit in a short: unchecked addition wraps to 34202 - 65536.
        Assert.Equal(-31334, Series.Create<short>([2, 200, 4000, 30000]).Sum());
    }

    [Fact]
    public void Sum_Int32_WrapsOnOverflow_SoTheLibraryMethodIsBoundNotLinq()
    {
        var series = Series.Create([int.MaxValue, 1]);

        // Enumerable.Sum checks integer overflow, so it throws for the same elements.
        _ = Assert.Throws<OverflowException>(() => Enumerable.Sum(series));

        Assert.Equal(int.MinValue, series.Sum());
        Assert.Equal(int.MinValue, series.AsReadOnly().Sum());

        IReadOnlySeries<int> readOnlyInterface = series;
        Assert.Equal(int.MinValue, readOnlyInterface.Sum());

        ISeries<int> interfaceTyped = series;
        Assert.Equal(int.MinValue, interfaceTyped.Sum());
    }

    [Fact]
    public void Sum_NullSeries_Throws()
    {
        IReadOnlySeries<int> series = null!;
        _ = Assert.Throws<ArgumentNullException>(() => series.Sum());
    }

    // -------- Max and Min --------

    [Fact]
    public void MaxAndMin_ReturnTheExtremes()
    {
        var ints = Series.Create([5, -2, 9, 0, 9, -7, 3]);
        Assert.Equal(9, ints.Max());
        Assert.Equal(-7, ints.Min());

        var doubles = Series.Create([2.5, -0.5, 8.25, 8.0, -3.75]);
        Assert.Equal(8.25, doubles.Max());
        Assert.Equal(-3.75, doubles.Min());

        var floats = Series.Create([2.5f, -0.5f, 8.25f]).AsReadOnly();
        Assert.Equal(8.25f, floats.Max());
        Assert.Equal(-0.5f, floats.Min());
    }

    [Fact]
    public void MaxAndMin_OfASingleElement_AreThatElement()
    {
        var series = Series.Create([42]);
        Assert.Equal(42, series.Max());
        Assert.Equal(42, series.Min());
    }

    [Fact]
    public void MaxAndMin_WithInfinity()
    {
        var series = Series.Create([1.0, double.PositiveInfinity, double.NegativeInfinity]);
        Assert.Equal(double.PositiveInfinity, series.Max());
        Assert.Equal(double.NegativeInfinity, series.Min());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(4)]
    public void Max_WithNaN_IsNaN_SoTheLibraryMethodIsBoundNotLinq(int position)
    {
        double[] values = [1.0, 2.0, 3.0, 4.0, 5.0];
        values[position] = double.NaN;
        var series = Series.Create(values);

        // Enumerable.Max skips NaN unless every element is NaN.
        Assert.False(double.IsNaN(Enumerable.Max(series)));

        Assert.True(double.IsNaN(series.Max()));
        Assert.True(double.IsNaN(series.AsReadOnly().Max()));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(4)]
    public void Min_WithNaN_IsNaN(int position)
    {
        float[] values = [1.0f, 2.0f, 3.0f, 4.0f, 5.0f];
        values[position] = float.NaN;

        Assert.True(float.IsNaN(Series.Create(values).Min()));
    }

    [Fact]
    public void MaxAndMin_OfAnEmptySeries_ThrowArgumentException_SoTheLibraryMethodIsBoundNotLinq()
    {
        var empty = Series.Create<int>(0);

        // Enumerable.Max and Enumerable.Min throw InvalidOperationException for an empty source.
        _ = Assert.Throws<InvalidOperationException>(() => Enumerable.Max(empty));

        _ = Assert.Throws<ArgumentException>(() => empty.Max());
        _ = Assert.Throws<ArgumentException>(() => empty.Min());
        _ = Assert.Throws<ArgumentException>(() => ReadOnlySeries<double>.Empty.Max());
        _ = Assert.Throws<ArgumentException>(() => ReadOnlySeries<double>.Empty.Min());
    }

    [Fact]
    public void MaxAndMin_NullSeries_Throw()
    {
        IReadOnlySeries<int> series = null!;
        _ = Assert.Throws<ArgumentNullException>(() => series.Max());
        _ = Assert.Throws<ArgumentNullException>(() => series.Min());
    }

    // -------- EqualsAll and EqualsAny --------

    [Fact]
    public void EqualsAll_SeriesSeries()
    {
        var x = Series.Create([1, 2, 3]);

        Assert.True(x.EqualsAll(Series.Create([1, 2, 3])));
        Assert.True(x.EqualsAll(Series.Create([1, 2, 3]).AsReadOnly()));
        Assert.False(x.EqualsAll(Series.Create([1, 2, 4])));
        Assert.False(x.EqualsAll(Series.Create([0, 2, 3])));
    }

    [Fact]
    public void EqualsAll_SeriesScalar()
    {
        Assert.True(Series.Create([5, 5, 5]).EqualsAll(5));
        Assert.False(Series.Create([5, 5, 6]).EqualsAll(5));
        Assert.False(Series.Create([4, 5, 5]).EqualsAll(5));
    }

    [Fact]
    public void EqualsAny_SeriesSeries()
    {
        var x = Series.Create([1, 2, 3]);

        Assert.True(x.EqualsAny(Series.Create([9, 9, 3])));
        Assert.True(x.EqualsAny(Series.Create([1, 9, 9]).AsReadOnly()));
        Assert.False(x.EqualsAny(Series.Create([3, 1, 2])));
    }

    [Fact]
    public void EqualsAny_SeriesScalar()
    {
        Assert.True(Series.Create([1, 2, 3]).EqualsAny(3));
        Assert.True(Series.Create([1, 2, 3]).EqualsAny(1));
        Assert.False(Series.Create([1, 2, 3]).EqualsAny(4));
    }

    [Fact]
    public void EqualsAllAndAny_IgnoreNames()
    {
        var x = Series.Create([1, 2], "x");
        var y = Series.Create([1, 2], "y");

        Assert.True(x.EqualsAll(y));
        Assert.True(x.EqualsAny(y));
    }

    [Fact]
    public void EqualsAllAndAny_OfEmptySeries()
    {
        var empty = Series.Create<int>(0);

        Assert.True(empty.EqualsAll(Series.Create<int>(0)));
        Assert.True(empty.EqualsAll(7));
        Assert.False(empty.EqualsAny(Series.Create<int>(0)));
        Assert.False(empty.EqualsAny(7));
    }

    [Fact]
    public void EqualsAllAndAny_NaNIsNotEqualToItself()
    {
        var x = Series.Create([double.NaN, 1.0]);

        Assert.False(x.EqualsAll(x));
        Assert.True(x.EqualsAny(x));
        Assert.False(x.EqualsAny(double.NaN));
        Assert.False(Series.Create([double.NaN]).EqualsAll(double.NaN));
        Assert.False(Series.Create([double.NaN]).EqualsAny(Series.Create([double.NaN])));
    }

    [Fact]
    public void EqualsAllAndAny_DifferentLengths_Throw()
    {
        var x = Series.Create([1, 2, 3]);
        var shorter = Series.Create([1, 2]);
        var empty = Series.Create<int>(0);

        _ = Assert.Throws<NumericsArgumentException>(() => x.EqualsAll(shorter));
        _ = Assert.Throws<NumericsArgumentException>(() => shorter.EqualsAll(x));
        _ = Assert.Throws<NumericsArgumentException>(() => x.EqualsAll(empty));
        _ = Assert.Throws<NumericsArgumentException>(() => x.EqualsAny(shorter));
        _ = Assert.Throws<NumericsArgumentException>(() => shorter.EqualsAny(x));
        _ = Assert.Throws<NumericsArgumentException>(() => empty.EqualsAny(x));
    }

    [Fact]
    public void EqualsAllAndAny_NullSeries_Throw()
    {
        var x = Series.Create([1, 2, 3]);
        IReadOnlySeries<int> none = null!;

        _ = Assert.Throws<ArgumentNullException>(() => none.EqualsAll(x));
        _ = Assert.Throws<ArgumentNullException>(() => x.EqualsAll(none));
        _ = Assert.Throws<ArgumentNullException>(() => none.EqualsAll(1));
        _ = Assert.Throws<ArgumentNullException>(() => none.EqualsAny(x));
        _ = Assert.Throws<ArgumentNullException>(() => x.EqualsAny(none));
        _ = Assert.Throws<ArgumentNullException>(() => none.EqualsAny(1));
    }
}
