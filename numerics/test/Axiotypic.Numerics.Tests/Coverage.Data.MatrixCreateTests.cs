// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics;

public class CoverageDataMatrixCreateTests
{
    [Fact]
    public void Create_WithNoValuesAndNoShape_ReturnsTheEmptyMatrix()
    {
        var matrix = Matrix.Create<int>([], 0, 0);

        Assert.True(matrix.Equals(NumericMatrix<int>.Empty));
        Assert.Equal(0, matrix.RowCount);
        Assert.Equal(0, matrix.ColumnCount);
    }

    [Theory]
    [InlineData(0, 3)]
    [InlineData(2, 0)]
    public void Create_WithNoValuesAndOneZeroDimension_KeepsTheShape(int rows, int columns)
    {
        var matrix = Matrix.Create<int>([], rows, columns);

        Assert.Equal(rows, matrix.RowCount);
        Assert.Equal(columns, matrix.ColumnCount);
        Assert.Empty(matrix.ToArray());
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 3)]
    [InlineData(2, 0)]
    [InlineData(1, 2)]
    public void Create_WithMoreValuesThanCells_ThrowsArgumentException(int rows, int columns)
    {
        var ex = Assert.Throws<ArgumentException>(() => Matrix.Create([1, 2, 3], rows, columns));

        Assert.Contains("too large", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Create_FromASpan_CopiesTheValues()
    {
        Span<int> source = [1, 2, 3, 4];

        var matrix = Matrix.Create(source, 2, 2);
        source[0] = 100;

        Assert.Equal([1, 2, 3, 4], matrix.ToArray().Cast<int>());
    }

    [Fact]
    public void Create_FromNoRows_ReturnsTheEmptyMatrix()
    {
        IReadOnlyList<IReadOnlyList<int>> rows = [];

        var matrix = Matrix.Create(rows);

        Assert.True(matrix.Equals(NumericMatrix<int>.Empty));
    }

    [Fact]
    public void Create_FromRows_CopiesTheValues()
    {
        int[] first = [1, 2];
        IReadOnlyList<IReadOnlyList<int>> rows = [first, new List<int> { 3, 4 }];

        var matrix = Matrix.Create(rows);
        first[0] = 100;

        Assert.Equal(2, matrix.RowCount);
        Assert.Equal(2, matrix.ColumnCount);
        Assert.Equal([1, 2, 3, 4], matrix.ToArray().Cast<int>());
    }

    [Fact]
    public void Create_FromRows_RejectsNullAndNullRows()
    {
        IReadOnlyList<IReadOnlyList<int>> nullFirst = [null!, new[] { 1 }];
        IReadOnlyList<IReadOnlyList<int>> nullLater = [new[] { 1 }, null!];

        _ = Assert.Throws<ArgumentNullException>(() => Matrix.Create((IReadOnlyList<IReadOnlyList<int>>)null!));
        var first = Assert.Throws<ArgumentException>(() => Matrix.Create(nullFirst));
        var later = Assert.Throws<ArgumentException>(() => Matrix.Create(nullLater));

        Assert.StartsWith("Every row must be non-null.", first.Message, StringComparison.Ordinal);
        Assert.StartsWith("Every row must be non-null.", later.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Create_FromRows_RejectsNullRowsBeforeSizingTheMatrix()
    {
        var rows = new IReadOnlyList<int>[50_000];
        rows[0] = new int[50_000];

        Assert.Throws<ArgumentException>("source", () => Matrix.Create<int>(rows));
    }

    [Fact]
    public void Create_FromRowsOfEqualLength_FillsEveryCell()
    {
        IReadOnlyList<int> first = [1, 2, 3];
        IReadOnlyList<int> second = [4, 5, 6];

        var matrix = Matrix.Create([first, second]);

        Assert.Equal(2, matrix.RowCount);
        Assert.Equal(3, matrix.ColumnCount);
        Assert.Equal(6, matrix[1, 2]);
    }
}
