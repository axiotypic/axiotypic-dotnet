// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public partial class SeriesPrimitivesTests
{
    [Fact]
    public void Divide_SeriesSeries_ReturnsQuotient()
    {
        var lhs = Series.Create([10, 20, 30, 40, 50], "a");
        var rhs = Series.Create([2, 4, 5, 8, 10], "b");

        var result = lhs.Divide(rhs);

        Assert.Equal(5, result[0]);
        Assert.Equal(5, result[1]);
        Assert.Equal(6, result[2]);
        Assert.Equal(5, result[3]);
        Assert.Equal(5, result[4]);
    }

    [Fact]
    public void Divide_SeriesScalar_ReturnsQuotient()
    {
        var series = Series.Create([10, 20, 30]);

        var result = series.Divide(2);

        Assert.Equal(5, result[0]);
        Assert.Equal(10, result[1]);
        Assert.Equal(15, result[2]);
    }
}
