// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public class SeriesExtensionsIndexOfTests
{
    [Fact]
    public void IndexOf_Value_FoundAtFirstOccurrence()
    {
        var series = Series.Create([1, 2, 3, 2, 1]);

        Assert.Equal(1, series.IndexOf(2));
    }

    [Fact]
    public void IndexOf_Value_NotFound_ReturnsNegativeOne()
    {
        var series = Series.Create([1, 2, 3]);

        Assert.Equal(-1, series.IndexOf(99));
    }

    [Fact]
    public void IndexOf_Span_FindsContiguousMatch()
    {
        var series = Series.Create([1, 2, 3, 4, 5, 2, 3]);
        ReadOnlySpan<int> needle = [2, 3];

        Assert.Equal(1, series.IndexOf(needle));
    }

    [Fact]
    public void IndexOf_Span_NotFound_ReturnsNegativeOne()
    {
        var series = Series.Create([1, 2, 3]);
        ReadOnlySpan<int> needle = [9, 9];

        Assert.Equal(-1, series.IndexOf(needle));
    }

    [Fact]
    public void LastIndexOf_Value_FoundAtLastOccurrence()
    {
        var series = Series.Create([1, 2, 3, 2, 1]);

        Assert.Equal(3, series.LastIndexOf(2));
    }

    [Fact]
    public void LastIndexOf_Value_NotFound_ReturnsNegativeOne()
    {
        var series = Series.Create([1, 2, 3]);

        Assert.Equal(-1, series.LastIndexOf(99));
    }

    [Fact]
    public void IndexOf_NullSeries_Throws()
    {
        IReadOnlySeries<int> series = null!;

        _ = Assert.Throws<ArgumentNullException>(() => series.IndexOf(1));
    }
}
