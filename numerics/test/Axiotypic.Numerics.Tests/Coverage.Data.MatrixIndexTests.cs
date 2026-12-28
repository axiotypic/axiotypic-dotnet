// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics;

public class CoverageDataMatrixIndexTests
{
    [Fact]
    public void Zero_IsTheOrigin()
    {
        Assert.Equal(0, MatrixIndex.Zero.Row);
        Assert.Equal(0, MatrixIndex.Zero.Column);
        Assert.Equal(new MatrixIndex(0, 0), MatrixIndex.Zero);
        Assert.Equal(default, MatrixIndex.Zero);
    }

    [Fact]
    public void Equality_ComparesRowAndColumn()
    {
        var index = new MatrixIndex(1, 2);

        Assert.Equal(new MatrixIndex(1, 2), index);
        Assert.NotEqual(new MatrixIndex(2, 1), index);
        Assert.NotEqual(new MatrixIndex(1, 3), index);
        Assert.Equal(new MatrixIndex(1, 2).GetHashCode(), index.GetHashCode());
    }

    [Fact]
    public void TupleConversions_RoundTrip()
    {
        MatrixIndex index = (3, 4);
        (int row, int column) tuple = index;

        Assert.Equal(3, index.Row);
        Assert.Equal(4, index.Column);
        Assert.Equal((3, 4), tuple);
    }

    [Fact]
    public void AMatrixIndexFromASearch_IndexesTheMatrix()
    {
        var matrix = Matrix.Create([1, 2, 3, 4, 5, 6], 2, 3);

        var index = matrix.IndexOf(5);
        matrix[index] = 50;

        Assert.Equal(new MatrixIndex(1, 1), index);
        Assert.Equal(50, matrix[1, 1]);
    }
}
