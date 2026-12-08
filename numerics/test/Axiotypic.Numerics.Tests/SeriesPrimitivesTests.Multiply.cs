// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public partial class SeriesPrimitivesTests
{
    [Fact]
    public void Multiply_SeriesSeries_ReturnsProduct()
    {
        var lhs = Series.Create([1, 2, 3, 4, 5], "a");
        var rhs = Series.Create([2, 2, 2, 2, 2], "b");

        var result = lhs.Multiply(rhs);

        Assert.Equal(2, result[0]);
        Assert.Equal(4, result[1]);
        Assert.Equal(6, result[2]);
        Assert.Equal(8, result[3]);
        Assert.Equal(10, result[4]);
    }

    [Fact]
    public void Multiply_SeriesScalar_ReturnsProduct()
    {
        var series = Series.Create([1, 2, 3]);

        var result = series.Multiply(3);

        Assert.Equal(3, result[0]);
        Assert.Equal(6, result[1]);
        Assert.Equal(9, result[2]);
    }
}
