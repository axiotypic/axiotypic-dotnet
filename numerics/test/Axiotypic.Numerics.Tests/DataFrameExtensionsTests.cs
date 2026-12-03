// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public class DataFrameExtensionsTests
{
    private static readonly int[] s_sample = [1, 2, 3];

    [Fact]
    public void TryGetSeries_KnownColumn_ReturnsTrue()
    {
        var dataFrame = new DataFrame();
        var values = Series.Create(s_sample, "col1");
        dataFrame.Add(values);

        Assert.True(dataFrame.TryGetSeries("col1", out var series));
        Assert.NotNull(series);
        Assert.Equal("col1", series.Name);
    }

    [Fact]
    public void TryGetSeries_UnknownColumn_ReturnsFalse()
    {
        var dataFrame = new DataFrame();
        Assert.False(dataFrame.TryGetSeries("missing", out var series));
        Assert.Null(series);
    }

    [Fact]
    public void TryGetSeries_NullDataFrame_Throws()
    {
        IReadOnlyDataFrame? df = null;
        _ = Assert.Throws<ArgumentNullException>(() => df!.TryGetSeries("col1", out _));
    }
}
