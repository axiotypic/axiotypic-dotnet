// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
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
        _ = Assert.Throws<ArgumentException>(() => new NumericMatrix<int>(new int[5], 2, 3));
        _ = Assert.Throws<ArgumentException>(() => new ReadOnlyNumericMatrix<int>(new int[5], 2, 3));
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

        var ex = Assert.Throws<ArgumentException>(() => x.Add(y));
        Assert.Equal("Span2Ds must have the same dimensions.", ex.Message);
        _ = Assert.Throws<ArgumentException>(() => readOnly.Add(y));
    }
}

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

public class CoverageDataMatrixAddTests
{
    public static TheoryData<bool, bool> Layouts => new()
    {
        { true, true },
        { true, false },
        { false, true },
        { false, false },
    };

    [Theory]
    [MemberData(nameof(Layouts))]
    public void Add_Scalar_WritesTheSumsToTheDestination(bool contiguousX, bool contiguousDestination)
    {
        var x = Build(contiguousX, 1, 2, 3, 4, out var xBuffer);
        var destination = Build(contiguousDestination, 0, 0, 0, 0, out var destinationBuffer);

        Matrix.Add(x, 10, destination);

        Assert.Equal([11, 12, 13, 14], destination.ToArray().Cast<int>());
        Assert.Equal([1, 2, 3, 4], x.ToArray().Cast<int>());
        AssertPaddingUntouched(contiguousX, xBuffer);
        AssertPaddingUntouched(contiguousDestination, destinationBuffer);
    }

    [Theory]
    [MemberData(nameof(Layouts))]
    public void Add_Matrix_WritesTheSumsToTheDestination(bool contiguousX, bool contiguousY)
    {
        var x = Build(contiguousX, 1, 2, 3, 4, out _);
        var y = Build(contiguousY, 10, 20, 30, 40, out _);
        var contiguousDestination = Build(true, 0, 0, 0, 0, out _);
        var paddedDestination = Build(false, 0, 0, 0, 0, out var paddedBuffer);

        Matrix.Add(x, y, contiguousDestination);
        Matrix.Add(x, y, paddedDestination);

        Assert.Equal([11, 22, 33, 44], contiguousDestination.ToArray().Cast<int>());
        Assert.Equal([11, 22, 33, 44], paddedDestination.ToArray().Cast<int>());
        AssertPaddingUntouched(false, paddedBuffer);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AddInPlace_Scalar_AddsToEveryElement(bool contiguous)
    {
        var x = Build(contiguous, 1, 2, 3, 4, out var buffer);

        Matrix.AddInPlace(x, 5);

        Assert.Equal([6, 7, 8, 9], x.ToArray().Cast<int>());
        AssertPaddingUntouched(contiguous, buffer);
    }

    [Theory]
    [MemberData(nameof(Layouts))]
    public void AddInPlace_Matrix_AddsElementwise(bool contiguousX, bool contiguousY)
    {
        var x = Build(contiguousX, 1, 2, 3, 4, out var xBuffer);
        var y = Build(contiguousY, 10, 20, 30, 40, out _);

        Matrix.AddInPlace(x, y);

        Assert.Equal([11, 22, 33, 44], x.ToArray().Cast<int>());
        Assert.Equal([10, 20, 30, 40], y.ToArray().Cast<int>());
        AssertPaddingUntouched(contiguousX, xBuffer);
    }

    [Fact]
    public void AddInPlace_WithItself_DoublesEveryElement()
    {
        var x = Matrix.Create([1, 2, 3, 4], 2, 2);

        Matrix.AddInPlace(x, x);

        Assert.Equal([2, 4, 6, 8], x.ToArray().Cast<int>());
    }

    [Fact]
    public void Add_WithEmptyMatrices_DoesNothing()
    {
        var empty = NumericMatrix<int>.Empty;

        Matrix.Add(empty, 1, empty);
        Matrix.Add(empty, empty, empty);
        Matrix.AddInPlace(empty, 1);
        Matrix.AddInPlace(empty, empty);

        Assert.Equal(0, empty.RowCount);
        Assert.Empty(empty.ToArray());
    }

    [Theory]
    [InlineData(3, 2)]
    [InlineData(2, 3)]
    public void Add_Scalar_WithADestinationOfAnotherShape_ThrowsArgumentException(int rows, int columns)
    {
        var x = new NumericMatrix<int>(2, 2);
        var destination = new NumericMatrix<int>(rows, columns);

        var ex = Assert.Throws<ArgumentException>(() => Matrix.Add(x, 1, destination));

        Assert.Equal("Span2Ds must have the same dimensions.", ex.Message);
    }

    [Theory]
    [InlineData(3, 2, 2, 2)]
    [InlineData(2, 3, 2, 2)]
    [InlineData(2, 2, 3, 2)]
    [InlineData(2, 2, 2, 3)]
    public void Add_Matrix_WithAnOperandOrDestinationOfAnotherShape_ThrowsArgumentException(
        int yRows,
        int yColumns,
        int destinationRows,
        int destinationColumns)
    {
        var x = new NumericMatrix<int>(2, 2);
        var y = new NumericMatrix<int>(yRows, yColumns);
        var destination = new NumericMatrix<int>(destinationRows, destinationColumns);

        var ex = Assert.Throws<ArgumentException>(() => Matrix.Add(x, y, destination));

        Assert.Equal("Span2Ds must have the same dimensions.", ex.Message);
    }

    [Theory]
    [InlineData(3, 2)]
    [InlineData(2, 3)]
    public void AddInPlace_Matrix_WithAnOperandOfAnotherShape_ThrowsAndLeavesTheTarget(int rows, int columns)
    {
        var x = Matrix.Create([1, 2, 3, 4], 2, 2);
        var y = new NumericMatrix<int>(rows, columns);

        var ex = Assert.Throws<ArgumentException>(() => Matrix.AddInPlace(x, y));

        Assert.Equal("Span2Ds must have the same dimensions.", ex.Message);
        Assert.Equal([1, 2, 3, 4], x.ToArray().Cast<int>());
    }

    [Fact]
    public void Primitives_Add_Scalar_OverPaddedSpans_WritesTheSums()
    {
        Span<int> xBuffer = [1, 2, 99, 3, 4, 99];
        Span<int> destinationBuffer = new int[6];
        var x = (ReadOnlySpan2D<int>)Span2D<int>.DangerousCreate(ref xBuffer[0], 2, 2, 1);
        var destination = Span2D<int>.DangerousCreate(ref destinationBuffer[0], 2, 2, 1);

        NumericMatrixPrimitives.Add(x, 10, destination);

        Assert.True(destinationBuffer.SequenceEqual([11, 12, 0, 13, 14, 0]));
    }

    [Fact]
    public void Primitives_AddInPlace_OverPaddedSpans_AddsOnlyTheMatrixElements()
    {
        Span<int> xBuffer = [1, 2, 99, 3, 4, 99];
        Span<int> yBuffer = [10, 20, 77, 30, 40, 77];
        var x = Span2D<int>.DangerousCreate(ref xBuffer[0], 2, 2, 1);
        var y = (ReadOnlySpan2D<int>)Span2D<int>.DangerousCreate(ref yBuffer[0], 2, 2, 1);

        NumericMatrixPrimitives.AddInPlace(x, y);
        NumericMatrixPrimitives.AddInPlace(x, 100);

        Assert.True(xBuffer.SequenceEqual([111, 122, 99, 133, 144, 99]));
    }

    // A 2x2 matrix over its own buffer: either four contiguous elements, or six elements with one element
    // of padding (99) after each row, which the matrix operations must take row by row.
    private static NumericMatrix<int> Build(bool contiguous, int a, int b, int c, int d, out int[] buffer)
    {
        if (contiguous)
        {
            buffer = [a, b, c, d];
            return new NumericMatrix<int>(buffer, 2, 2);
        }

        buffer = [a, b, 99, c, d, 99];
        return new NumericMatrix<int>(new Memory2D<int>(buffer, 0, 2, 2, 1));
    }

    private static void AssertPaddingUntouched(bool contiguous, int[] buffer)
    {
        if (!contiguous)
        {
            Assert.Equal(99, buffer[2]);
            Assert.Equal(99, buffer[5]);
        }
    }
}

public class CoverageDataMatrixSearchTests
{
    private static NumericMatrix<int> Sample => new([[1, 2], [3, 4], [2, 6]]);

    private static NumericMatrix<byte> ByteSample => new([[1, 2], [3, 4], [2, 6]]);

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
