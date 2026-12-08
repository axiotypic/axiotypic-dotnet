// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public partial class SeriesComparisonTests
{
    [Fact]
    public void GreaterThanOrEqual_SeriesSeries_ReturnsTrue_WhenStrictlyGreater()
    {
        var v1 = Series.Create([2, 200, 4000, 30000]);
        var v2 = Series.Create([1, 100, 2000, 10000]);
        var result = v1.GreaterThanOrEqual(v2);
        Assert.Equal([true, true, true, true], [.. result]);
    }

    [Fact]
    public void GreaterThanOrEqual_SeriesSeries_ReturnsTrue_WhenEqual()
    {
        var v1 = Series.Create([1, 100, 2000, 10000]);
        var v2 = Series.Create([1, 100, 2000, 10000]);
        var result = v1.GreaterThanOrEqual(v2);
        Assert.Equal([true, true, true, true], [.. result]);
    }

    [Fact]
    public void GreaterThanOrEqual_SeriesSeries_ReturnsFalse_WhenStrictlyLess()
    {
        var v1 = Series.Create([2, 200, 4000, 30000]);
        var v2 = Series.Create([3, 300, 5000, 40000]);
        var result = v1.GreaterThanOrEqual(v2);
        Assert.Equal([false, false, false, false], [.. result]);
    }

    [Fact]
    public void GreaterThanOrEqual_SeriesSeries_MixedResults()
    {
        var v1 = Series.Create([1, 2, 3, 4]);
        var v2 = Series.Create([2, 2, 2, 2]);
        var result = v1.GreaterThanOrEqual(v2);
        Assert.Equal([false, true, true, true], [.. result]);
    }

    [Fact]
    public void GreaterThanOrEqual_SeriesScalar_MixedResults()
    {
        var v = Series.Create([1, 2, 3, 4]);
        var result = v.GreaterThanOrEqual(2);
        Assert.Equal([false, true, true, true], [.. result]);
    }

    [Fact]
    public void GreaterThanOrEqual_ScalarSeries_MixedResults()
    {
        var v = Series.Create([1, 2, 3, 4]);
        var result = 2.GreaterThanOrEqual(v);
        Assert.Equal([true, true, false, false], [.. result]);
    }

    [Fact]
    public void GreaterThanOrEqual_Double_MixedResults()
    {
        var v1 = Series.Create([1.0, 2.0, 3.0, 4.0]);
        var v2 = Series.Create([2.0, 2.0, 2.0, 2.0]);
        var result = v1.GreaterThanOrEqual(v2);
        Assert.Equal([false, true, true, true], [.. result]);
    }

    [Fact]
    public void GreaterThanOrEqual_NullX_Throws()
    {
        IReadOnlySeries<int> x = null!;
        var y = Series.Create([1, 2]);
        _ = Assert.Throws<ArgumentNullException>(() => x.GreaterThanOrEqual(y));
    }

    [Fact]
    public void GreaterThanOrEqual_NullY_Throws()
    {
        var x = Series.Create([1, 2]);
        IReadOnlySeries<int> y = null!;
        _ = Assert.Throws<ArgumentNullException>(() => x.GreaterThanOrEqual(y));
    }

    [Fact]
    public void GreaterThanOrEqual_LengthMismatch_Throws()
    {
        var x = Series.Create([1, 2, 3]);
        var y = Series.Create([1, 2]);
        _ = Assert.Throws<NumericsArgumentException>(() => x.GreaterThanOrEqual(y));
    }
}
