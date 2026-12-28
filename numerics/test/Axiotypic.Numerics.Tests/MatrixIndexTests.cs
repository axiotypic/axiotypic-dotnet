// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics;

public class MatrixIndexTests
{
    [Fact]
    public void Implicit_conversion_tuple()
    {
        var index = new MatrixIndex(1, 2);
        var tuple = (1, 2);
        var index2 = (MatrixIndex)tuple;
        var tuple2 = (ValueTuple<int, int>)index;

        Assert.Equal(index, index2);
        Assert.Equal(tuple, tuple2);
    }

    [Fact]
    public void Deconstruct_returns_row_and_column()
    {
        var index = new MatrixIndex(3, 4);

        var (row, column) = index;

        Assert.Equal(3, row);
        Assert.Equal(4, column);
    }
}
