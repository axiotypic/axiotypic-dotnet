// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;
using CommunityToolkit.HighPerformance;

namespace Axiotypic.Numerics;

public class CoverageDataReadOnlyNumericMatrixTests
{
    [Fact]
    public void Empty_HasNoRowsOrColumns()
    {
        var empty = ReadOnlyNumericMatrix<int>.Empty;

        Assert.Equal(0, empty.RowCount);
        Assert.Equal(0, empty.ColumnCount);
        Assert.Empty(empty.ToArray());
        Assert.True(empty.Equals(default));
        Assert.False(empty.Contains(0));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 4)]
    [InlineData(3, 2)]
    public void Constructor_WithDimensions_CreatesAZeroedMatrix(int rows, int columns)
    {
        var matrix = new ReadOnlyNumericMatrix<int>(rows, columns);

        Assert.Equal(rows, matrix.RowCount);
        Assert.Equal(columns, matrix.ColumnCount);
        Assert.All(matrix.ToArray().Cast<int>(), static value => Assert.Equal(0, value));
    }

    [Fact]
    public void Constructor_WithATwoDimensionalArray_WrapsItWithoutCopying()
    {
#pragma warning disable CA1814 // The constructor under test takes a multidimensional array
        var data = new int[2, 2];
#pragma warning restore CA1814

        var matrix = new ReadOnlyNumericMatrix<int>(data);
        data[1, 0] = 3;

        Assert.Equal(2, matrix.RowCount);
        Assert.Equal(2, matrix.ColumnCount);
        Assert.Equal(3, matrix[1, 0]);
        Assert.Equal(3, matrix[new MatrixIndex(1, 0)]);
        Assert.Equal(0, matrix[0, 0]);
    }

    [Fact]
    public void Constructor_WithAFlatArray_WrapsItRowByRow()
    {
        int[] data = [1, 2, 3, 4, 5, 6];

        var matrix = new ReadOnlyNumericMatrix<int>(data, 3, 2);
        data[0] = 10;

        Assert.Equal(3, matrix.RowCount);
        Assert.Equal(2, matrix.ColumnCount);
        Assert.Equal(10, matrix[0, 0]);
        Assert.Equal(6, matrix[(2, 1)]);
        Assert.True(matrix.RowSpan(0).SequenceEqual([10, 2]));
        Assert.True(matrix.RowSpan(2).SequenceEqual([5, 6]));
    }

    [Fact]
    public void Constructor_WithMemory_WrapsIt()
    {
        int[] data = [1, 2, 3, 4];

        var matrix = new ReadOnlyNumericMatrix<int>(new ReadOnlyMemory2D<int>(data, 2, 2));

        Assert.Equal(4, matrix[1, 1]);
        Assert.Equal([1, 2, 3, 4], matrix.ToArray().Cast<int>());
    }

    [Fact]
    public void ImplicitConversion_FromAMatrix_SharesItsStorage()
    {
        var matrix = Matrix.Create([1, 2, 3, 4], 2, 2);

        ReadOnlyNumericMatrix<int> readOnly = matrix;
        matrix[0, 1] = 20;

        Assert.Equal(20, readOnly[0, 1]);
        Assert.Equal(2, readOnly.RowCount);
        Assert.Equal(2, readOnly.ColumnCount);
    }

    [Fact]
    public void ToArray_ReturnsACopy()
    {
        ReadOnlyNumericMatrix<int> matrix = Matrix.Create([1, 2, 3, 4], 2, 2);

        var array = matrix.ToArray();
        array[1, 1] = 100;

        Assert.Equal([1, 2, 3, 100], array.Cast<int>());
        Assert.Equal(4, matrix[1, 1]);
    }

    [Fact]
    public void Add_ReturnsANewMatrix()
    {
        ReadOnlyNumericMatrix<int> x = Matrix.Create([1, 2, 3, 4, 5, 6], 3, 2);
        var y = Matrix.Create([10, 20, 30, 40, 50, 60], 3, 2);

        var sum = x.Add(y);

        Assert.Equal(3, sum.RowCount);
        Assert.Equal(2, sum.ColumnCount);
        Assert.Equal([11, 22, 33, 44, 55, 66], sum.ToArray().Cast<int>());
        Assert.Equal([1, 2, 3, 4, 5, 6], x.ToArray().Cast<int>());
    }

    [Fact]
    public void Equality_IsByStorageAndShape_NotByContent()
    {
        int[] data = [1, 2, 3, 4];
        var matrix = new ReadOnlyNumericMatrix<int>(data, 2, 2);
        var sameStorage = new ReadOnlyNumericMatrix<int>(data, 2, 2);
        var otherShape = new ReadOnlyNumericMatrix<int>(data, 4, 1);
        var sameContent = new ReadOnlyNumericMatrix<int>([1, 2, 3, 4], 2, 2);

        Assert.True(matrix.Equals(sameStorage));
        Assert.True(matrix == sameStorage);
        Assert.False(matrix != sameStorage);
        Assert.True(matrix.Equals((object)sameStorage));
        Assert.Equal(matrix.GetHashCode(), sameStorage.GetHashCode());

        Assert.False(matrix.Equals(otherShape));
        Assert.False(matrix.Equals(sameContent));
        Assert.False(matrix == sameContent);
        Assert.True(matrix != sameContent);

        Assert.False(matrix.Equals((object?)null));
        Assert.False(matrix.Equals("matrix"));
    }
}
