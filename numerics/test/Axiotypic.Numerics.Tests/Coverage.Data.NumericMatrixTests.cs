// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using Axiotypic.Numerics.LinearAlgebra;
using CommunityToolkit.HighPerformance;

namespace Axiotypic.Numerics;

public class CoverageDataNumericMatrixTests
{
    [Fact]
    public void Arithmetic_WithOverlappingRows_RejectsTheDestinationBeforeWriting()
    {
        int[] data = [1, 2, 0, 3, 4, 0, 5, 6];
        var original = data.ToArray();
        var source = new NumericMatrix<int>(new Memory2D<int>(data, 0, 2, 2, 1));
        var destination = new NumericMatrix<int>(new Memory2D<int>(data, 3, 2, 2, 1));
        var other = new NumericMatrix<int>([1, 2, 3, 4], 2, 2);

        _ = Assert.Throws<ArgumentException>(() => Matrix.Add<int>(source, 1, destination));
        _ = Assert.Throws<ArgumentException>(() => Matrix.Add<int>(other, source, destination));
        _ = Assert.Throws<ArgumentException>(() => Matrix.AddInPlace<int>(destination, source));
        _ = Assert.Throws<ArgumentException>(
            () => NumericMatrixPrimitives.Multiply<int>(source.Span, other.Span, destination.Span));

        Assert.Equal(original, data);
    }

    [Fact]
    public void Arithmetic_SameStartWithDifferentStrides_RejectsTheDestinationBeforeWriting()
    {
        int[] data = [1, 2, 3, 4, 5, 6];
        var source = new NumericMatrix<int>(new Memory2D<int>(data, 0, 2, 2, 1));
        var destination = new NumericMatrix<int>(data, 2, 2);

        _ = Assert.Throws<ArgumentException>(() => Matrix.Add<int>(source, 1, destination));
        Assert.Equal([1, 2, 3, 4, 5, 6], data);
    }

    [Fact]
    public void Arithmetic_DisjointColumnsAndInPlaceOperations_AreAllowed()
    {
        int[] data = [1, 0, 2, 0, 3, 0];
        var left = new NumericMatrix<int>(new Memory2D<int>(data, 0, 3, 1, 1));
        var right = new NumericMatrix<int>(new Memory2D<int>(data, 1, 3, 1, 1));

        Matrix.Add<int>(left, 10, right);
        Matrix.AddInPlace<int>(right, right);

        Assert.Equal([1, 22, 2, 24, 3, 26], data);
    }

    [Fact]
    public void Empty_HasNoRowsOrColumns()
    {
        var empty = NumericMatrix<int>.Empty;

        Assert.Equal(0, empty.RowCount);
        Assert.Equal(0, empty.ColumnCount);
        Assert.Empty(empty.ToArray());
        Assert.True(empty.Equals(default));
        Assert.False(empty.Contains(0));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 3)]
    [InlineData(2, 0)]
    [InlineData(2, 3)]
    public void Constructor_WithDimensions_CreatesAZeroedMatrix(int rows, int columns)
    {
        var matrix = new NumericMatrix<double>(rows, columns);

        Assert.Equal(rows, matrix.RowCount);
        Assert.Equal(columns, matrix.ColumnCount);
        Assert.Equal(rows * columns, matrix.ToArray().Length);
        Assert.All(matrix.ToArray().Cast<double>(), static value => Assert.Equal(0.0, value));
    }

    [Theory]
    [InlineData(-1, 2)]
    [InlineData(2, -1)]
    public void Constructor_WithANegativeDimension_ThrowsArgumentOutOfRangeException(int rows, int columns)
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new NumericMatrix<int>(rows, columns));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new ReadOnlyNumericMatrix<int>(rows, columns));
    }

    [Fact]
    public void Constructor_WithDimensionsWhoseProductOverflows_ThrowsOverflowException()
    {
        _ = Assert.Throws<OverflowException>(() => new NumericMatrix<int>(50_000, 50_000));
        _ = Assert.Throws<OverflowException>(() => new ReadOnlyNumericMatrix<int>(50_000, 50_000));
    }

    [Fact]
    public void Constructor_WithATwoDimensionalArray_WrapsItWithoutCopying()
    {
#pragma warning disable CA1814 // The constructor under test takes a multidimensional array
        var data = new int[2, 3];
#pragma warning restore CA1814
        data[0, 0] = 1;
        data[1, 2] = 6;

        var matrix = new NumericMatrix<int>(data);
        data[0, 1] = 2;
        matrix[1, 0] = 4;

        Assert.Equal(2, matrix.RowCount);
        Assert.Equal(3, matrix.ColumnCount);
        Assert.Equal(1, matrix[0, 0]);
        Assert.Equal(2, matrix[0, 1]);
        Assert.Equal(6, matrix[1, 2]);
        Assert.Equal(4, data[1, 0]);
    }

    [Fact]
    public void Constructor_WithAFlatArray_WrapsItRowByRow()
    {
        int[] data = [1, 2, 3, 4, 5, 6];

        var matrix = new NumericMatrix<int>(data, 2, 3);
        data[5] = 60;

        Assert.Equal(3, matrix[0, 2]);
        Assert.Equal(4, matrix[1, 0]);
        Assert.Equal(60, matrix[1, 2]);
        Assert.True(matrix.RowSpan(1).SequenceEqual([4, 5, 60]));
    }

    [Fact]
    public void Constructor_WithAFlatArrayThatIsTooShort_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>("data", () => new NumericMatrix<int>(new int[5], 2, 3));
        Assert.Throws<ArgumentException>("data", () => new ReadOnlyNumericMatrix<int>(new int[5], 2, 3));
    }

    [Theory]
    [InlineData(-1, 2, "rows")]
    [InlineData(2, -1, "columns")]
    public void Constructor_WithAFlatArray_NamesTheInvalidDimension(int rows, int columns, string parameter)
    {
        Assert.Throws<ArgumentOutOfRangeException>(parameter, () => new NumericMatrix<int>([], rows, columns));
        Assert.Throws<ArgumentOutOfRangeException>(parameter, () => new ReadOnlyNumericMatrix<int>([], rows, columns));
    }

    [Fact]
    public void Constructor_WithANullArray_ThrowsArgumentNullException()
    {
        Assert.Equal("data", Assert.Throws<ArgumentNullException>(() => new NumericMatrix<int>((int[])null!, 2, 3)).ParamName);
        Assert.Equal("data", Assert.Throws<ArgumentNullException>(() => new NumericMatrix<int>((int[])null!, 0, 0)).ParamName);
        Assert.Equal("data", Assert.Throws<ArgumentNullException>(() => new NumericMatrix<int>((int[,])null!)).ParamName);
        Assert.Equal("data", Assert.Throws<ArgumentNullException>(() => new NumericMatrix<int>((int[][])null!)).ParamName);
        Assert.Equal("data", Assert.Throws<ArgumentNullException>(() => new ReadOnlyNumericMatrix<int>((int[])null!, 2, 3)).ParamName);
        Assert.Equal("data", Assert.Throws<ArgumentNullException>(() => new ReadOnlyNumericMatrix<int>((int[,])null!)).ParamName);
    }

    [Fact]
    public void Indexers_OutOfRange_ThrowIndexOutOfRangeException()
    {
        var matrix = Matrix.Create([1, 2, 3, 4, 5, 6], 2, 3);
        ReadOnlyNumericMatrix<int> readOnly = matrix;

        _ = Assert.Throws<IndexOutOfRangeException>(() => matrix[2, 0]);
        _ = Assert.Throws<IndexOutOfRangeException>(() => matrix[0, 3]);
        _ = Assert.Throws<IndexOutOfRangeException>(() => matrix[-1, 0]);
        _ = Assert.Throws<IndexOutOfRangeException>(() => matrix[new MatrixIndex(2, 0)]);
        _ = Assert.Throws<IndexOutOfRangeException>(() => matrix[0, 3] = 1);
        _ = Assert.Throws<IndexOutOfRangeException>(() => matrix[new MatrixIndex(0, -1)] = 1);
        _ = Assert.Throws<IndexOutOfRangeException>(() => readOnly[2, 0]);
        _ = Assert.Throws<IndexOutOfRangeException>(() => readOnly[new MatrixIndex(0, 3)]);
    }

    [Fact]
    public void ToArray_ReturnsACopy()
    {
        var matrix = Matrix.Create([1, 2, 3, 4, 5, 6], 2, 3);

        var array = matrix.ToArray();
        array[0, 0] = 100;

        Assert.Equal(2, array.GetLength(0));
        Assert.Equal(3, array.GetLength(1));
        Assert.Equal([100, 2, 3, 4, 5, 6], array.Cast<int>());
        Assert.Equal(1, matrix[0, 0]);
    }

    [Fact]
    public void Equality_IsByStorageAndShape_NotByContent()
    {
        int[] data = [1, 2, 3, 4];
        var matrix = new NumericMatrix<int>(data, 2, 2);
        var sameStorage = new NumericMatrix<int>(data, 2, 2);
        var otherShape = new NumericMatrix<int>(data, 1, 4);
        var sameContent = new NumericMatrix<int>([1, 2, 3, 4], 2, 2);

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
        Assert.False(matrix.Equals((object)(ReadOnlyNumericMatrix<int>)matrix));
    }

    [Fact]
    public void Add_ReturnsANewMatrixAndLeavesTheOperands()
    {
        var x = Matrix.Create([1.5, 2.5, 3.5, 4.5], 2, 2);
        var y = Matrix.Create([10.0, 20.0, 30.0, 40.0], 2, 2);

        var sum = x.Add(y);

        Assert.Equal([11.5, 22.5, 33.5, 44.5], sum.ToArray().Cast<double>());
        Assert.Equal([1.5, 2.5, 3.5, 4.5], x.ToArray().Cast<double>());
        Assert.Equal([10.0, 20.0, 30.0, 40.0], y.ToArray().Cast<double>());
        Assert.False(sum.Equals(x));
    }

    [Theory]
    [InlineData(2, 3)]
    [InlineData(3, 2)]
    [InlineData(1, 4)]
    public void Add_WithAMatrixOfAnotherShape_ThrowsArgumentException(int rows, int columns)
    {
        var x = new NumericMatrix<int>(2, 2);
        var y = new NumericMatrix<int>(rows, columns);
        ReadOnlyNumericMatrix<int> readOnly = x;

        Assert.Throws<ArgumentException>("other", () => x.Add(y));
        Assert.Throws<ArgumentException>("other", () => readOnly.Add(y));
    }
}
