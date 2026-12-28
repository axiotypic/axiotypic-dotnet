// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;
using CommunityToolkit.HighPerformance;

namespace Axiotypic.Numerics;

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
