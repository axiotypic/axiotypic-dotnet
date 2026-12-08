// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public partial class SeriesPrimitivesTests
{
    [Fact]
    public void Subtract_SeriesSeries_ReturnsDifference()
    {
        var lhs = Series.Create([10, 20, 30, 40, 50], "a");
        var rhs = Series.Create([1, 2, 3, 4, 5], "b");

        var result = lhs.Subtract(rhs);

        Assert.Equal(9, result[0]);
        Assert.Equal(18, result[1]);
        Assert.Equal(27, result[2]);
        Assert.Equal(36, result[3]);
        Assert.Equal(45, result[4]);
    }

    [Fact]
    public void Subtract_SeriesScalar_ReturnsDifference()
    {
        var series = Series.Create([10, 20, 30]);

        var result = series.Subtract(5);

        Assert.Equal(5, result[0]);
        Assert.Equal(15, result[1]);
        Assert.Equal(25, result[2]);
    }
}
