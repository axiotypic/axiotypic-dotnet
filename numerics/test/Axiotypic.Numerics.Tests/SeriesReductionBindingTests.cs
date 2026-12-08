// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Linq;
using Axiotypic.Numerics;

#pragma warning disable IDE0130 // Namespace does not match folder structure

// Deliberately outside Axiotypic.Numerics: a consumer imports the library and LINQ side by side, so
// neither is nearer. These tests prove that series.Sum(), Max() and Min() still bind to the library.
namespace ConsumerOfNumerics;

public class SeriesReductionBindingTests
{
    [Fact]
    public void Sum_BindsToTheLibrary_WhichDoesNotCheckOverflow()
    {
        var series = Series.Create([int.MaxValue, 1]);

        // Enumerable.Sum(IEnumerable<int>) throws OverflowException here.
        Assert.Equal(int.MinValue, series.Sum());
        _ = Assert.Throws<OverflowException>(() => series.AsEnumerable().Sum());
    }

    [Fact]
    public void Max_And_Min_BindToTheLibrary_WhichPropagatesNaN()
    {
        var series = Series.Create([1.0, double.NaN, 3.0]);

        // Enumerable.Max(IEnumerable<double>) skips NaN and returns 3.
        Assert.True(double.IsNaN(series.Max()));
        Assert.True(double.IsNaN(series.Min()));
        Assert.Equal(3.0, series.AsEnumerable().Max());
    }

    [Fact]
    public void Sum_BindsToTheLibrary_ForAReadOnlySeries()
    {
        ReadOnlySeries<int> series = Series.Create([int.MaxValue, 1]);

        Assert.Equal(int.MinValue, series.Sum());
    }
}
