// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public partial class SeriesComparisonTests
{
    [Fact]
    public void LessThanOrEqual_SeriesSeries_ReturnsTrue_WhenStrictlyLess()
    {
        var v1 = Series.Create([1, 100, 2000, 10000]);
        var v2 = Series.Create([2, 200, 4000, 30000]);
        var result = v1.LessThanOrEqual(v2);
        Assert.Equal([true, true, true, true], [.. result]);
    }

    [Fact]
    public void LessThanOrEqual_SeriesSeries_ReturnsTrue_WhenEqual()
    {
        var v1 = Series.Create([1, 100, 2000, 10000]);
        var v2 = Series.Create([1, 100, 2000, 10000]);
        var result = v1.LessThanOrEqual(v2);
        Assert.Equal([true, true, true, true], [.. result]);
    }

    [Fact]
    public void LessThanOrEqual_SeriesSeries_ReturnsFalse_WhenStrictlyGreater()
    {
        var v1 = Series.Create([3, 300, 5000, 40000]);
        var v2 = Series.Create([2, 200, 4000, 30000]);
        var result = v1.LessThanOrEqual(v2);
        Assert.Equal([false, false, false, false], [.. result]);
    }

    [Fact]
    public void LessThanOrEqual_SeriesSeries_MixedResults()
    {
        var v1 = Series.Create([1, 2, 3, 4]);
        var v2 = Series.Create([2, 2, 2, 2]);
        var result = v1.LessThanOrEqual(v2);
        Assert.Equal([true, true, false, false], [.. result]);
    }

    [Fact]
    public void LessThanOrEqual_SeriesScalar_MixedResults()
    {
        var v = Series.Create([1, 2, 3, 4]);
        var result = v.LessThanOrEqual(2);
        Assert.Equal([true, true, false, false], [.. result]);
    }

    [Fact]
    public void LessThanOrEqual_ScalarSeries_MixedResults()
    {
        var v = Series.Create([1, 2, 3, 4]);
        var result = 2.LessThanOrEqual(v);
        Assert.Equal([false, true, true, true], [.. result]);
    }

    [Fact]
    public void LessThanOrEqual_Double_MixedResults()
    {
        var v1 = Series.Create([1.0, 2.0, 3.0, 4.0]);
        var v2 = Series.Create([2.0, 2.0, 2.0, 2.0]);
        var result = v1.LessThanOrEqual(v2);
        Assert.Equal([true, true, false, false], [.. result]);
    }

    [Fact]
    public void LessThanOrEqual_NullX_Throws()
    {
        IReadOnlySeries<int> x = null!;
        var y = Series.Create([1, 2]);
        _ = Assert.Throws<ArgumentNullException>(() => x.LessThanOrEqual(y));
    }

    [Fact]
    public void LessThanOrEqual_NullY_Throws()
    {
        var x = Series.Create([1, 2]);
        IReadOnlySeries<int> y = null!;
        _ = Assert.Throws<ArgumentNullException>(() => x.LessThanOrEqual(y));
    }

    [Fact]
    public void LessThanOrEqual_LengthMismatch_Throws()
    {
        var x = Series.Create([1, 2, 3]);
        var y = Series.Create([1, 2]);
        _ = Assert.Throws<NumericsArgumentException>(() => x.LessThanOrEqual(y));
    }
}
