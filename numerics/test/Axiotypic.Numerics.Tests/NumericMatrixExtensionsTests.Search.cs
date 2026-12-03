// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public class NumericMatrixExtensionsTests
{
    [Fact]
    public void Contains()
    {
        var m = new NumericMatrix<int>([[1, 2], [3, 4], [5, 6]]);
        Assert.True(m.Contains(4));
        Assert.True(m.Contains(5));
        Assert.False(m.Contains(7));
        Assert.False(m.Contains(8));
    }

    [Fact]
    public void ContainsAny()
    {
        var m = new NumericMatrix<int>([[1, 2], [3, 4], [5, 6]]);
        Assert.True(m.ContainsAny([7, 4]));
    }

    [Fact]
    public void IndexOf()
    {
        var m = new NumericMatrix<int>([[1, 2], [3, 4], [5, 6]]);
        var l = m.IndexOf(4);
        Assert.Equal(new(1, 1), l);
    }

}
