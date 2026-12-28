// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics;

public class NumericMatrixTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(42, 4)]
    [InlineData(4, 42)]
    public void Init_Array_Rows_Columns(int rows, int columns)
    {
        var array = new int[rows * columns];

        var m = new NumericMatrix<int>(array, rows, columns);

        Assert.Equal(rows, m.RowCount);
        Assert.Equal(columns, m.ColumnCount);
    }

    [Fact]
    public void Can_init_with_jagged_array()
    {
        var m = new NumericMatrix<int>([[1, 2], [3, 4], [5, 6]]);

        Assert.Equal(3, m.RowCount);
        Assert.Equal(2, m.ColumnCount);
    }

    [Fact]
    public void RowsOfUnequalLength_AreRejectedBeforeTheMatrixIsAllocated()
    {
        const int Length = 2_048;
        foreach (var second in new int[]?[] { [], null })
        {
            var rows = new int[Length][];
            rows[0] = new int[Length];
            rows[1] = second!;

            var before = AllocationCounter.Start();
            var error = Record.Exception(() => new NumericMatrix<int>(rows));
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.Equal("data", Assert.IsType<ArgumentException>(error).ParamName);

            // The matrix would take 16 MB.
            Assert.InRange(allocated, 0, 1 << 20);
        }
    }

    [Fact]
    public void Can_init_with_span()
    {
        Span<int> s = [1, 2, 3, 4, 5, 6];
        var m = Matrix.Create(s, 3, 2);

        Assert.Equal(3, m.RowCount);
        Assert.Equal(2, m.ColumnCount);
    }

    [Fact]
    public void Create_WithShortSpan_PadsTrailingCellsWithDefault()
    {
        var m = Matrix.Create([1, 2, 3, 4], 2, 3);

        Assert.Equal(2, m.RowCount);
        Assert.Equal(3, m.ColumnCount);
        Assert.Equal(1, m[0, 0]);
        Assert.Equal(2, m[0, 1]);
        Assert.Equal(3, m[0, 2]);
        Assert.Equal(4, m[1, 0]);
        Assert.Equal(0, m[1, 1]);
        Assert.Equal(0, m[1, 2]);
    }

    [Fact]
    public void Create_WithEmptySpanAndNonEmptyShape_PadsWithDefault()
    {
        ReadOnlySpan<int> source = [];

        var m = Matrix.Create(source, 2, 2);

        Assert.Equal(2, m.RowCount);
        Assert.Equal(2, m.ColumnCount);
        Assert.Equal(0, m[0, 0]);
        Assert.Equal(0, m[0, 1]);
        Assert.Equal(0, m[1, 0]);
        Assert.Equal(0, m[1, 1]);
    }

    [Fact]
    public void Create_WithTooLongSpan_Throws()
    {
        _ = Assert.Throws<ArgumentException>(() => Matrix.Create([1, 2, 3], 1, 2));
    }

    [Fact]
    public void Create_WithShortRows_PadsTrailingCellsWithDefault()
    {
        IReadOnlyList<IReadOnlyList<int>> rows = [new[] { 1, 2, 3 }, new[] { 4 }];

        var m = Matrix.Create(rows);

        Assert.Equal(2, m.RowCount);
        Assert.Equal(3, m.ColumnCount);
        Assert.Equal(1, m[0, 0]);
        Assert.Equal(2, m[0, 1]);
        Assert.Equal(3, m[0, 2]);
        Assert.Equal(4, m[1, 0]);
        Assert.Equal(0, m[1, 1]);
        Assert.Equal(0, m[1, 2]);
    }

    [Fact]
    public void Create_WithLongRows_IgnoresValuesBeyondFirstRowWidth()
    {
        IReadOnlyList<IReadOnlyList<int>> rows = [new[] { 1, 2 }, new[] { 3, 4, 5 }];

        var m = Matrix.Create(rows);

        Assert.Equal(2, m.RowCount);
        Assert.Equal(2, m.ColumnCount);
        Assert.Equal(1, m[0, 0]);
        Assert.Equal(2, m[0, 1]);
        Assert.Equal(3, m[1, 0]);
        Assert.Equal(4, m[1, 1]);
    }

    [Fact]
    public void Add()
    {
        var m1 = Matrix.Create([1, 2, 3, 4, 5, 6], 3, 2);
        var m2 = Matrix.Create([1, 2, 3, 4, 5, 6], 3, 2);

        var m3 = m1.Add(m2);

        Assert.Equal(3, m3.RowCount);
        Assert.Equal(2, m3.ColumnCount);
        Assert.Equal(2, m3[0, 0]);
        Assert.Equal(4, m3[0, 1]);
        Assert.Equal(6, m3[1, 0]);
        Assert.Equal(8, m3[1, 1]);
        Assert.Equal(10, m3[2, 0]);
        Assert.Equal(12, m3[2, 1]);
    }

    [Fact]
    public void MatrixIndex_indexer_gets_and_sets_value()
    {
        var matrix = Matrix.Create([1, 2, 3, 4], 2, 2);
        MatrixIndex index = (1, 0);

        matrix[index] = 42;

        Assert.Equal(42, matrix[1, 0]);
        Assert.Equal(42, matrix[index]);
    }

    [Fact]
    public void RowSpan_returns_mutable_row_view()
    {
        var matrix = Matrix.Create([1, 2, 3, 4], 2, 2);

        var row = matrix.RowSpan(1);
        row[0] = 42;

        Assert.True(row.SequenceEqual([42, 4]));
        Assert.Equal(42, matrix[1, 0]);
    }

    [Fact]
    public void Constructor_And_Create_ValidateDimensionsOverflowAndJaggedRows()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new NumericMatrix<int>(-2, -3));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Matrix.Create<int>([], -1, 2));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Matrix.Create<int>([], 2, -1));
        _ = Assert.Throws<OverflowException>(() => Matrix.Create<int>([], 50_000, 50_000));
        _ = Assert.Throws<ArgumentException>(() => new NumericMatrix<int>([[1, 2], [3]]));
    }
}
