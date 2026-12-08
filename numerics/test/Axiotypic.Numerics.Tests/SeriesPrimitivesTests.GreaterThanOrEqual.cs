// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public partial class SeriesPrimitivesTests
{
    [Fact]
    public void GreaterThanOrEqual_SeriesSeries_Int32()
    {
        var left = Series.Create([2, 200, 4000, 30000], "left");
        var right = Series.Create([1, 100, 4000, 40000], "right");
        var result = left.GreaterThanOrEqual(right);
        Assert.Equal([true, true, true, false], [.. result]);
    }

    [Fact]
    public void GreaterThanOrEqual_SeriesScalar_Int32()
    {
        var left = Series.Create([1, 2, 3, 4]);
        var result = left.GreaterThanOrEqual(2);
        Assert.Equal([false, true, true, true], [.. result]);
    }

    [Fact]
    public void GreaterThanOrEqual_ScalarSeries_Int32()
    {
        var right = Series.Create([1, 2, 3, 4]);
        var result = 2.GreaterThanOrEqual(right);
        Assert.Equal([true, true, false, false], [.. result]);
    }

    [Fact]
    public void GreaterThanOrEqual_NullSeries_Throws()
    {
        IReadOnlySeries<int> left = null!;
        var right = Series.Create([1, 2]);
        _ = Assert.Throws<ArgumentNullException>(() => left.GreaterThanOrEqual(right));
    }

    [Fact]
    public void GreaterThanOrEqual_SeriesSeries_DifferentLengths_Throws()
    {
        var left = Series.Create([1, 2, 3]);
        var right = Series.Create([1, 2]);
        _ = Assert.Throws<NumericsArgumentException>(() => left.GreaterThanOrEqual(right));
    }
}
