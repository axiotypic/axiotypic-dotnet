// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public partial class SeriesPrimitivesTests
{
    [Fact]
    public void Add_Int32()
    {
        var series = Series.Create([1, 2, 3, 4, 5], "series1");
        var addend = Series.Create([1, 2, 3, 4, 5], "series1");

        var result = series.Add(addend);

        Assert.Equal(2, result[0]);
        Assert.Equal(4, result[1]);
        Assert.Equal(6, result[2]);
        Assert.Equal(8, result[3]);
        Assert.Equal(10, result[4]);
        // LHS.Name is carried through binary arithmetic by convention; since both operands
        // were created with "series1", the result also carries "series1".
        Assert.Equal("series1", result.Name);
    }
}
