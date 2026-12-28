// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using Axiotypic.Numerics.LinearAlgebra;
using CommunityToolkit.HighPerformance;

namespace Axiotypic.Numerics;

public class CoverageDataMatrixSearchTests
{
    private static NumericMatrix<int> Sample => new([[1, 2], [3, 4], [2, 6]]);

    private static NumericMatrix<byte> ByteSample => new([[1, 2], [3, 4], [2, 6]]);

    [Fact]
    public void Searches_RejectNullSearchValuesEvenWithoutRows()
    {
        SearchValues<byte> values = null!;
        var matrix = NumericMatrix<byte>.Empty;
        ReadOnlyNumericMatrix<byte> readOnly = matrix;

        Assert.Throws<ArgumentNullException>("values", () => matrix.ContainsAny(values));
        Assert.Throws<ArgumentNullException>("values", () => readOnly.ContainsAny(values));
        Assert.Throws<ArgumentNullException>("values", () => matrix.RowIndexesOfAny(values).Length);
        Assert.Throws<ArgumentNullException>("values", () => readOnly.RowIndexesOfAny(values).Length);
    }

    [Fact]
    public void Contains_OnAReadOnlyMatrix_FindsAPresentValueOnly()
    {
        ReadOnlyNumericMatrix<int> matrix = Sample;

        Assert.True(matrix.Contains(6));
        Assert.True(matrix.Contains(1));
        Assert.False(matrix.Contains(5));
    }

    [Fact]
    public void ContainsAny_FindsAnyOfTheValues()
    {
        var matrix = Sample;
        ReadOnlyNumericMatrix<int> readOnly = matrix;

        Assert.True(matrix.ContainsAny([9, 6]));
        Assert.False(matrix.ContainsAny([9, 8]));
        Assert.False(matrix.ContainsAny([]));
        Assert.True(readOnly.ContainsAny([9, 6]));
        Assert.False(readOnly.ContainsAny([9, 8]));
        Assert.False(readOnly.ContainsAny([]));
    }

    [Fact]
    public void ContainsAny_WithSearchValues_FindsAnyOfTheValues()
    {
        ReadOnlyNumericMatrix<byte> matrix = ByteSample;

        Assert.True(matrix.ContainsAny(SearchValues.Create([(byte)9, (byte)6])));
        Assert.False(matrix.ContainsAny(SearchValues.Create([(byte)9, (byte)8])));
    }

    [Fact]
    public void IndexOf_ReturnsTheFirstMatchSearchingByRows()
    {
        var matrix = Sample;
        ReadOnlyNumericMatrix<int> readOnly = matrix;

        Assert.Equal(new MatrixIndex(0, 1), matrix.IndexOf(2));
        Assert.Equal(new MatrixIndex(2, 1), matrix.IndexOf(6));
        Assert.Equal(new MatrixIndex(0, 1), readOnly.IndexOf(2));
        Assert.Equal(new MatrixIndex(1, 0), readOnly.IndexOf(3));
    }

    [Fact]
    public void IndexOf_AMissingValue_ReturnsMinusOneForRowAndColumn()
    {
        var matrix = Sample;
        ReadOnlyNumericMatrix<int> readOnly = matrix;

        Assert.Equal(new MatrixIndex(-1, -1), matrix.IndexOf(42));
        Assert.Equal(new MatrixIndex(-1, -1), readOnly.IndexOf(42));
        Assert.Equal(new MatrixIndex(-1, -1), NumericMatrix<int>.Empty.IndexOf(0));
    }

    [Fact]
    public void RowIndexesOf_ReturnsOneIndexPerRow_WithColumnMinusOneWhereTheValueIsMissing()
    {
        var matrix = Sample;
        ReadOnlyNumericMatrix<int> readOnly = matrix;
        MatrixIndex[] expected = [new(0, 1), new(1, -1), new(2, 0)];

        Assert.Equal(expected, matrix.RowIndexesOf(2).ToArray());
        Assert.Equal(expected, readOnly.RowIndexesOf(2).ToArray());
        Assert.Empty(NumericMatrix<int>.Empty.RowIndexesOf(2).ToArray());
    }

    [Fact]
    public void RowIndexesOfAny_ReturnsTheFirstMatchInEachRow()
    {
        var matrix = Sample;
        ReadOnlyNumericMatrix<int> readOnly = matrix;
        MatrixIndex[] expected = [new(0, -1), new(1, 0), new(2, 1)];

        Assert.Equal(expected, matrix.RowIndexesOfAny([6, 3]).ToArray());
        Assert.Equal(expected, readOnly.RowIndexesOfAny([6, 3]).ToArray());

        MatrixIndex[] expectedForOtherValues = [new(0, 0), new(1, 1), new(2, -1)];
        Assert.Equal(expectedForOtherValues, matrix.RowIndexesOfAny([4, 1]).ToArray());
    }

    [Fact]
    public void RowIndexesOfAny_WithSearchValues_ReturnsTheFirstMatchInEachRow()
    {
        var matrix = ByteSample;
        ReadOnlyNumericMatrix<byte> readOnly = matrix;
        var values = SearchValues.Create([(byte)6, (byte)3]);
        MatrixIndex[] expected = [new(0, -1), new(1, 0), new(2, 1)];

        Assert.Equal(expected, matrix.RowIndexesOfAny(values).ToArray());
        Assert.Equal(expected, readOnly.RowIndexesOfAny(values).ToArray());
    }

    [Fact]
    public void Searches_OfAMatrixWhoseRowsAreNotContiguous_SearchOnlyItsOwnElements()
    {
        // The middle column of 1 to 9 laid out 3 by 3: 2, 5 and 8, with the other two columns between its rows.
        var matrix = new NumericMatrix<int>(new Memory2D<int>([1, 2, 3, 4, 5, 6, 7, 8, 9], offset: 1, height: 3, width: 1, pitch: 2));
        ReadOnlyNumericMatrix<int> readOnly = matrix;

        Assert.False(matrix.Span.TryGetSpan(out _));

        Assert.True(matrix.Contains(8));
        Assert.False(matrix.Contains(4));
        Assert.True(readOnly.Contains(2));
        Assert.False(readOnly.Contains(9));

        Assert.True(matrix.ContainsAny([4, 5]));
        Assert.False(matrix.ContainsAny([1, 3, 6]));
        Assert.True(readOnly.ContainsAny([9, 8]));
        Assert.False(readOnly.ContainsAny([7]));

        Assert.Equal(new MatrixIndex(2, 0), matrix.IndexOf(8));
        Assert.Equal(new MatrixIndex(1, 0), readOnly.IndexOf(5));
        Assert.Equal(new MatrixIndex(-1, -1), matrix.IndexOf(4));
        Assert.Equal(new MatrixIndex(-1, -1), readOnly.IndexOf(6));

        MatrixIndex[] expected = [new(0, -1), new(1, 0), new(2, -1)];
        Assert.Equal(expected, matrix.RowIndexesOf(5).ToArray());
        Assert.Equal(expected, readOnly.RowIndexesOfAny([5, 4]).ToArray());
    }

    [Fact]
    public void ContainsAny_WithSearchValues_OfAMatrixWhoseRowsAreNotContiguous_SearchesOnlyItsOwnElements()
    {
        // The middle column of 1 to 6 laid out 2 by 3: 2 and 5.
        ReadOnlyNumericMatrix<byte> matrix = new NumericMatrix<byte>(
            new Memory2D<byte>([1, 2, 3, 4, 5, 6], offset: 1, height: 2, width: 1, pitch: 2));

        Assert.True(matrix.ContainsAny(SearchValues.Create([(byte)9, (byte)5])));
        Assert.False(matrix.ContainsAny(SearchValues.Create([(byte)1, (byte)6])));
    }
}
