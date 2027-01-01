// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics;

public class MatrixCopyTests
{
    public static TheoryData<int, int> ZeroDimensions => new() { { 0, 0 }, { 0, 3 }, { 2, 0 }, { int.MaxValue, 0 } };

    // In unchecked 32-bit arithmetic, the last two products wrap to 0 and 1, matching the source lengths.
    public static TheoryData<int, int, int> WrongLengths => new()
    {
        { 5, 2, 3 }, { 7, 2, 3 }, { 0, 2, 3 }, { 1, 0, 0 }, { 1, 0, 3 }, { 1, 2, 0 }, { 0, 65_536, 65_536 },
        { 1, int.MaxValue, int.MaxValue },
    };

    [Fact]
    public void WrapReadsTheArrayByRowAndSharesIt()
    {
        int[] values = [1, 2, 3, 4, 5, 6];

        var matrix = Matrix.Wrap(values, 2, 3);

        AssertRows(matrix, [1, 2, 3], [4, 5, 6]);
        values[5] = 60;
        matrix[1, 0] = 40;
        AssertRows(matrix, [1, 2, 3], [40, 5, 60]);
        Assert.Equal([1, 2, 3, 40, 5, 60], values);
    }

    [Fact]
    public void CopyOfAnArrayIsIndependent()
    {
        int[] values = [1, 2, 3, 4, 5, 6];

        AssertIndependent(Matrix.Copy(values, 2, 3), () => values[5] = 60, () => values[3]);
    }

    [Fact]
    public void CopyOfASpanIsIndependent()
    {
        int[] values = [1, 2, 3, 4, 5, 6];

        AssertIndependent(Matrix.Copy(values.AsSpan(), 2, 3), () => values[5] = 60, () => values[3]);
        values[5] = 6;
        AssertIndependent(Matrix.Copy((ReadOnlySpan<int>)values, 2, 3), () => values[5] = 60, () => values[3]);
        AssertRows(Matrix.Copy([1, 2, 3, 4, 5, 6], 2, 3), [1, 2, 3], [4, 5, 6]);
    }

    [Fact]
    public void CopyOfRowsIsIndependent()
    {
        int[][] jagged = [[1, 2, 3], [4, 5, 6]];
        List<int> second = [4, 5, 6];
        IReadOnlyList<IReadOnlyList<int>> lists = [[1, 2, 3], second];

        AssertIndependent(Matrix.Copy(jagged), () => jagged[1][2] = 60, () => jagged[1][0]);
        AssertIndependent(Matrix.Copy(lists), () => second[2] = 60, () => second[0]);
        AssertRows(Matrix.Copy([[1, 2, 3], [4, 5, 6]]), [1, 2, 3], [4, 5, 6]);
    }

    [Theory]
    [MemberData(nameof(ZeroDimensions))]
    public void AZeroDimensionKeepsTheShape(int rows, int columns)
    {
        foreach (var matrix in new[]
        {
            Matrix.Wrap(Array.Empty<int>(), rows, columns), Matrix.Copy(Array.Empty<int>(), rows, columns),
            Matrix.Copy(ReadOnlySpan<int>.Empty, rows, columns),
        })
        {
            Assert.Equal(rows, matrix.RowCount);
            Assert.Equal(columns, matrix.ColumnCount);
        }
    }

    [Fact]
    public void RowsWithoutValuesKeepTheirCount()
    {
        foreach (var count in new[] { 0, 2 })
        {
            var rows = Enumerable.Repeat(Array.Empty<int>(), count).ToArray();
            foreach (var matrix in new[] { Matrix.Copy(rows), Matrix.Copy((IReadOnlyList<IReadOnlyList<int>>)rows) })
            {
                Assert.Equal(count, matrix.RowCount);
                Assert.Equal(0, matrix.ColumnCount);
            }
        }
    }

    [Theory]
    [MemberData(nameof(WrongLengths))]
    public void AnyOtherLengthIsRejected(int length, int rows, int columns)
    {
        var values = new double[length];

        _ = Assert.Throws<ArgumentException>("values", () => Matrix.Wrap(values, rows, columns));
        _ = Assert.Throws<ArgumentException>("values", () => Matrix.Copy(values, rows, columns));
        _ = Assert.Throws<ArgumentException>("values", () => Matrix.Copy((ReadOnlySpan<double>)values, rows, columns));
    }

    [Fact]
    public void TheMessageGivesBothLengths()
    {
        var error = Assert.Throws<ArgumentException>("values", () => Matrix.Copy([1, 2, 3, 4, 5], 2, 3));

        Assert.StartsWith("A 2 by 3 matrix needs 6 values, but the source has 5.", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-1, 3, "rows")]
    [InlineData(2, -1, "columns")]
    [InlineData(-2, -3, "rows")]
    public void ANegativeDimensionIsRejected(int rows, int columns, string parameter)
    {
        // The product of the last two dimensions is the length of the array.
        var values = new double[6];

        _ = Assert.Throws<ArgumentOutOfRangeException>(parameter, () => Matrix.Wrap(values, rows, columns));
        _ = Assert.Throws<ArgumentOutOfRangeException>(parameter, () => Matrix.Copy(values, rows, columns));
        _ = Assert.Throws<ArgumentOutOfRangeException>(parameter,
            () => Matrix.Copy((ReadOnlySpan<double>)values, rows, columns));
    }

    [Fact]
    public void ANullSourceIsRejected()
    {
        _ = Assert.Throws<ArgumentNullException>("values", () => Matrix.Wrap<int>(null!, 0, 0));
        _ = Assert.Throws<ArgumentNullException>("values", () => Matrix.Copy((int[])null!, 0, 0));
        _ = Assert.Throws<ArgumentNullException>("rows", () => Matrix.Copy((int[][])null!));
        _ = Assert.Throws<ArgumentNullException>("rows", () => Matrix.Copy((IReadOnlyList<IReadOnlyList<int>>)null!));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void ANullRowIsRejected(int index)
    {
        int[][] rows = [[1, 2], [3, 4], [5, 6]];
        rows[index] = null!;

        var jagged = Assert.Throws<ArgumentException>("rows", () => Matrix.Copy(rows));
        var lists = Assert.Throws<ArgumentException>("rows", () => Matrix.Copy((IReadOnlyList<IReadOnlyList<int>>)rows));

        Assert.StartsWith($"The row at index {index} is null.", jagged.Message, StringComparison.Ordinal);
        Assert.Equal(jagged.Message, lists.Message);
    }

    [Fact]
    public void OnlyCreateFitsUnequalRowsToTheFirst()
    {
        NaInt<int>[][] rows = [[1, 2], [3, 4, 5], [6]];
        NaInt<int>[][] shortRow = [[1, 2], [3, 4], [6]];

        var error = Assert.Throws<ArgumentException>("rows", () => Matrix.Copy(rows));
        _ = Assert.Throws<ArgumentException>("rows", () => Matrix.Copy((IReadOnlyList<IReadOnlyList<NaInt<int>>>)rows));
        _ = Assert.Throws<ArgumentException>("rows", () => Matrix.Copy(shortRow));

        Assert.StartsWith("The row at index 1 has length 3, but the first row has length 2.", error.Message,
            StringComparison.Ordinal);

        // The last cell was never measured, but it is zero and not NA.
        var fitted = Matrix.Create(rows);
        AssertRows(fitted, [1, 2], [3, 4], [6, 0]);
        Assert.False(fitted[2, 1].IsNa);
    }

    [Fact]
    public void CopyKeepsZeroAndNaApart()
    {
        NaInt<int>[][] rows = [[0, NaInt<int>.Na, 2], [NaInt<int>.Na, 0, 5]];

        var fromRows = Matrix.Copy(rows);
        var fromValues = Matrix.Copy([.. rows.SelectMany(row => row)], 2, 3);

        foreach (var matrix in new[] { fromRows, fromValues })
        {
            Assert.Equal([false, true, false, true, false, false], matrix.ToArray().Cast<NaInt<int>>().Select(x => x.IsNa));
            Assert.Equal<NaInt<int>>(0, matrix[0, 0]);
            Assert.Equal<NaInt<int>>(0, matrix[1, 1]);
        }
    }

    [Fact]
    public void TheOlderCallsStillPadOrIgnoreValues()
    {
        int[] values = [1, 2, 3, 4, 5, 6, 7];

        AssertRows(new NumericMatrix<int>(values, 2, 3), [1, 2, 3], [4, 5, 6]);
        AssertRows(Matrix.Create<int>([1, 2, 3, 4, 5], 2, 3), [1, 2, 3], [4, 5, 0]);
    }

    [Fact]
    public void RowsAreCheckedBeforeTheMatrixIsAllocated()
    {
        const int Length = 2_048;
        var rows = new int[Length][];
        Array.Fill(rows, new int[Length]);
        rows[^1] = [];

        var before = AllocationCounter.Start();
        var error = Record.Exception(() => Matrix.Copy(rows));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal("rows", Assert.IsType<ArgumentException>(error).ParamName);
        Assert.InRange(allocated, 0, 1_000_000); // The matrix would take 16 MB.
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void ARowThatChangesWidthBetweenReadsIsRejected(int laterWidth)
    {
        var rows = new ChangingRows([[1, 2], [3, 4]], [[1, 2], new int[laterWidth]]);

        var error = Assert.Throws<ArgumentException>("rows", () => Matrix.Copy(rows));

        Assert.StartsWith($"The row at index 1 has length {laterWidth}, but the first row has length 2.", error.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void RowsWithTooManyCellsAreRejected()
    {
        var rows = new int[65_536][];
        Array.Fill(rows, new int[65_536]);

        _ = Assert.Throws<OverflowException>(() => Matrix.Copy(rows));
    }

    private static void AssertIndependent(NumericMatrix<int> matrix, Action changeSource, Func<int> readSource)
    {
        AssertRows(matrix, [1, 2, 3], [4, 5, 6]);
        changeSource();
        matrix[1, 0] = 40;
        AssertRows(matrix, [1, 2, 3], [40, 5, 6]);
        Assert.Equal(4, readSource());
    }

    private static void AssertRows<T>(NumericMatrix<T> matrix, params T[][] expected)
        where T : struct, System.Numerics.INumber<T>
    {
        Assert.Equal(expected.Length, matrix.RowCount);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], matrix.RowSpan(i).ToArray());
        }
    }

    /// <summary>Returns one set of rows the first time that each is read, and another set afterward.</summary>
    private sealed class ChangingRows(int[][] first, int[][] later) : IReadOnlyList<IReadOnlyList<int>>
    {
        private readonly bool[] _read = new bool[first.Length];

        public int Count => first.Length;

        public IReadOnlyList<int> this[int index]
        {
            get
            {
                var row = _read[index] ? later[index] : first[index];
                _read[index] = true;
                return row;
            }
        }

        public IEnumerator<IReadOnlyList<int>> GetEnumerator() => throw new NotSupportedException();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
