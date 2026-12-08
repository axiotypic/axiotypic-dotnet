// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public class SeriesExtensionsTests
{
    private static readonly int[] s_sample = [1, 2, 3, 4, 5];

    [Fact]
    public void IndexOf_FoundValue_ReturnsIndex()
    {
        var series = Series.Create(s_sample, "col");
        Assert.Equal(2, series.IndexOf(3));
    }

    [Fact]
    public void IndexOf_NotFoundValue_ReturnsMinusOne()
    {
        var series = Series.Create(s_sample, "col");
        Assert.Equal(-1, series.IndexOf(99));
    }

    [Fact]
    public void IndexOf_NullSeries_Throws()
    {
        IReadOnlySeries<int>? series = null;
        _ = Assert.Throws<ArgumentNullException>(() => series!.IndexOf(1));
    }

    [Fact]
    public void IndexOf_Span_FoundValue_ReturnsIndex()
    {
        var series = Series.Create(s_sample, "col");
        Assert.Equal(1, series.IndexOf(stackalloc int[] { 2, 3 }));
    }

    [Fact]
    public void IndexOf_Span_NullSeries_Throws()
    {
        _ = Assert.Throws<ArgumentNullException>(static () =>
        {
            IReadOnlySeries<int>? series = null;
            _ = series!.IndexOf(stackalloc int[] { 1, 2 });
        });
    }

    [Fact]
    public void LastIndexOf_FoundValue_ReturnsIndex()
    {
        var series = Series.Create(s_sample, "col");
        Assert.Equal(2, series.LastIndexOf(3));
    }

    [Fact]
    public void LastIndexOf_NullSeries_Throws()
    {
        IReadOnlySeries<int>? series = null;
        _ = Assert.Throws<ArgumentNullException>(() => series!.LastIndexOf(1));
    }
}
