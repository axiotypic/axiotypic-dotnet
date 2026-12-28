// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.


using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public partial class SeriesTests
{
    [Fact]
    public void Indexer_AcceptsIndexFromEnd()
    {
        var series = Series.Create([10, 20, 30]);
        Index penultimate = ^2;

        Assert.Equal(20, series[penultimate]);
    }

    [Fact]
    public void Create_FromMemory()
    {
        var source = Series.Create([1, 2, 3, 4, 5]);
        var series = Series.Create(source.AsMemory(), "TestSeries");

        Assert.NotNull(series);
        Assert.Equal("TestSeries", series.Name);
        Assert.Equal(5, series.Length);
        Assert.True(series.AsSpan().SequenceEqual([1, 2, 3, 4, 5]));
    }

    [Fact]
    public void Create_FromArray()
    {
        var array = new[] { 1, 2, 3, 4, 5 };
        var series = Series.Create(array, "TestSeries");

        Assert.NotNull(series);
        Assert.Equal("TestSeries", series.Name);
        Assert.Equal(5, series.Length);
        Assert.True(series.AsSpan().SequenceEqual(array));
    }

    [Fact]
    public void Create_FromReadOnlySpan()
    {
        var span = new ReadOnlySpan<int>([1, 2, 3, 4, 5]);
        var series = Series.Create(span, "TestSeries");

        Assert.NotNull(series);
        Assert.Equal("TestSeries", series.Name);
        Assert.Equal(5, series.Length);
        Assert.True(series.AsSpan().SequenceEqual(span.ToArray()));
    }

    [Fact]
    public void Create_FromLength()
    {
        var series = Series.Create<int>(5, "TestSeries");

        Assert.NotNull(series);
        Assert.Equal("TestSeries", series.Name);
        Assert.Equal(5, series.Length);
        Assert.True(series.AsSpan().SequenceEqual(new int[5]));
    }

    [Fact]
    public void Create_FromLengthAndScalar()
    {
        var series = Series.Create(5, 42, "TestSeries");

        Assert.NotNull(series);
        Assert.Equal("TestSeries", series.Name);
        Assert.Equal(5, series.Length);
        Assert.True(series.AsSpan().SequenceEqual([42, 42, 42, 42, 42]));
    }

    [Fact]
    public void CreateZeroes()
    {
        var series = Series.CreateZeroes<int>(5, "ZeroSeries");

        Assert.NotNull(series);
        Assert.Equal("ZeroSeries", series.Name);
        Assert.Equal(5, series.Length);
        Assert.True(series.AsSpan().SequenceEqual(new int[5]));
    }

    [Fact]
    public void CreateOnes()
    {
        var series = Series.CreateOnes<int>(5, "OneSeries");

        Assert.NotNull(series);
        Assert.Equal("OneSeries", series.Name);
        Assert.Equal(5, series.Length);
        Assert.True(series.AsSpan().SequenceEqual([1, 1, 1, 1, 1]));
    }

    [Fact]
    public void CreateUninitialized()
    {
        var series = Series.CreateUninitialized<int>(5, "UninitializedSeries");

        Assert.NotNull(series);
        Assert.Equal("UninitializedSeries", series.Name);
        Assert.Equal(5, series.Length);
        // CreateUninitialized returns a zero-initialized array
        Assert.True(series.AsSpan().SequenceEqual(new int[5]));
    }

    [Fact]
    public void CreateUninitialized_ChecksTheDefaultValueAgainstTheCategories()
    {
        var categories = CategorySet.CreateOrdered(1, 2, 3);
        _ = Assert.Throws<NumericsArgumentException>(() => Series.CreateUninitialized(2, "x", categories));
        _ = Assert.Throws<NumericsArgumentException>(
            () => Series.CreateUninitialized(2, "x", CategorySet.CreateOrdered("a", "b")));

        Assert.Equal(0, Series.CreateUninitialized(0, "x", categories).Length);
        Assert.Equal([0, 0], Series.CreateUninitialized(2, "x", CategorySet.CreateOrdered(0, 1)).ToArray());

        // The way to fill a series whose categories do not include zero.
        var series = Series.CreateUninitialized<int>(2, "x");
        series[0] = 3;
        series[1] = 1;
        Assert.Equal([2, 0], series.WithCategories(categories).CategoryCodes().ToArray());
    }

    [Fact]
    public void Create_Categorical_FromSeries()
    {
        var source = Series.Create([1, 2, 3, 4, 5]);
        var categories = new CategorySet<int>([1, 2, 3, 4, 5]);
        var series = Series.Create(source, "TestSeries", categories);

        Assert.NotNull(series);
        Assert.Equal("TestSeries", series.Name);
        Assert.Equal(5, series.Length);
        Assert.True(series.AsSpan().SequenceEqual([1, 2, 3, 4, 5]));
        Assert.Equal(categories, series.Categories);
    }

    [Fact]
    public void Create_Categorical_FromSeries_2()
    {
        var series = Series.Create([1, 2, 3, 4, 5], "TestSeries", categories: [1, 2, 3, 4, 5]);

        Assert.NotNull(series);
        Assert.Equal("TestSeries", series.Name);
        Assert.Equal(5, series.Length);
        Assert.True(series.AsSpan().SequenceEqual([1, 2, 3, 4, 5]));
        Assert.Equal(5, series.Categories.Count);
    }

    [Fact]
    public void Create_Categorical_FromSeries_Error()
    {
        _ = Assert.Throws<NumericsArgumentException>(() => Series.Create([11, 12, 13, 14, 15], categories: [1, 2, 3, 4, 5]));
    }

    [Fact]
    public void Slice_ShouldNotCopy()
    {
        // Arrange
        var series = Series.Create([1, 2, 3, 4, 5], "TestSeries");

        // Act
        var slice = series[..1];
        series[0] = 42; // Modify the first element of the original series

        // Assert
        Assert.Equal(42, slice[0]);
    }
}
