// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics;

public sealed class SparseMatrixTests
{
    // [0 2 0 0; 0 0 0 0; 1 0 0 -3]
    private static SparseMatrix<double> Example()
        => SparseMatrix.FromCompressedRows<double>(3, 4, [0, 1, 1, 3], [1, 0, 3], [2, 1, -3]);

    [Fact]
    public void CoordinatesAreSortedAndDuplicatesAreAddedInTheOrderGiven()
    {
        // Adding 1 to 1e16 first loses the 1, so the sum shows which pair was added first.
        var matrix = SparseMatrix.FromCoordinates<double>(
            3, 3, [2, 0, 2, 2, 0], [1, 2, 1, 1, 0], [1e16, 5, -1e16, 1, 4]);
        Assert.Equal([0, 2, 2, 3], matrix.RowOffsets);
        Assert.Equal([0, 2, 1], matrix.ColumnIndices);
        Assert.Equal([4.0, 5, 1], matrix.Values);
        Assert.Equal(3, matrix.StoredCount);
    }

    [Fact]
    public void ZerosThatTheCallerSuppliesAreStored()
    {
        var cancelled = SparseMatrix.FromCoordinates<double>(1, 3, [0, 0, 0], [2, 2, 0], [1.5, -1.5, 0]);
        Assert.Equal([0, 2], cancelled.ColumnIndices);
        Assert.Equal([0.0, 0], cancelled.Values);

        var scaled = Example().ScaleColumns([0, 1, 1, 1]);
        Assert.Equal(3, scaled.StoredCount);
        Assert.Equal([2.0, 0, -3], scaled.Values);
    }

    [Fact]
    public void DenseInputStoresNaNAndNotZeroOfEitherSign()
    {
        double[] data = [0, -0.0, double.NaN, 7, double.NegativeInfinity, 0, 0, 7];

        // The fourth column is padding.
        var matrix = SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(data, [2, 3], [4, 1]));
        Assert.Equal([0, 1, 2], matrix.RowOffsets);
        Assert.Equal([2, 0], matrix.ColumnIndices);
        Assert.Equal([double.NaN, double.NegativeInfinity], matrix.Values);
    }

    [Fact]
    public void DenseInputReadsStridedColumnsInOrderAndSkipsEmptyRows()
    {
        // The three columns are stored one after another.
        double[] data = [0, 0, 5, 2, 0, 0, -1, 0, 3];
        var matrix = SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(data, [3, 3], [1, 3]));
        Assert.Equal([0, 2, 2, 4], matrix.RowOffsets);
        Assert.Equal([1, 2, 0, 2], matrix.ColumnIndices);
        Assert.Equal([2.0, -1, 5, 3], matrix.Values);
    }

    [Fact]
    public void DenseInputStoresEveryCopyOfANonzeroBroadcastColumn()
    {
        double[] data = [-0.0, 4, 0, double.NaN];
        var matrix = SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(data, [4, 3], [1, 0]));
        Assert.Equal([0, 0, 3, 3, 6], matrix.RowOffsets);
        Assert.Equal([0, 1, 2, 0, 1, 2], matrix.ColumnIndices);
        Assert.Equal([4.0, 4, 4, double.NaN, double.NaN, double.NaN], matrix.Values);
    }

    [Fact]
    public void DenseInputRepeatsTheStoredEntriesOfAStridedRow()
    {
        double[] data = [-0.0, 9, -3, 9, 0, 9, double.NaN];
        var matrix = SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(data, [3, 4], [0, 2]));
        Assert.Equal([0, 2, 4, 6], matrix.RowOffsets);
        Assert.Equal([1, 3, 1, 3, 1, 3], matrix.ColumnIndices);
        Assert.Equal([-3.0, double.NaN, -3, double.NaN, -3, double.NaN], matrix.Values);

        var empty = SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>([0, -0.0], [3, 2], [0, 1]));
        Assert.Equal([0, 0, 0, 0], empty.RowOffsets);
        Assert.Equal(0, empty.StoredCount);

        var full = SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>([7], [2, 3], [0, 0]));
        Assert.Equal([0, 3, 6], full.RowOffsets);
        Assert.Equal([0, 1, 2, 0, 1, 2], full.ColumnIndices);
        Assert.Equal([7.0, 7, 7, 7, 7, 7], full.Values);
    }

    [Fact]
    public void RefusesTooManyBroadcastEntriesBeforeAllocatingRowOffsets()
    {
        Assert.SkipUnless(nint.Size == 8, "A 32-bit process cannot describe a tensor this large.");

        // One stored scalar expands to 2^31 entries. The offsets alone would take 4 MiB.
        double[] one = [1];
        var before = AllocationCounter.Start();
        Assert.Throws<NumericsArgumentException>("matrix", () =>
            SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(one, [1 << 20, 2048], [0, 0])));
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 1 << 20);
    }

    [Fact]
    public void DenseInputWithNoRowsOrNoColumnsKeepsItsShape()
    {
        // No array can hold a row this long, but there is no row to read.
        var wide = SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(Array.Empty<double>(), [0, int.MaxValue]));
        Assert.Equal((0, int.MaxValue, 0), (wide.RowCount, wide.ColumnCount, wide.StoredCount));
        Assert.Equal([0], wide.RowOffsets);

        var tall = SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(Array.Empty<double>(), [3, 0]));
        Assert.Equal((3, 0, 0), (tall.RowCount, tall.ColumnCount, tall.StoredCount));
        Assert.Equal([0, 0, 0, 0], tall.RowOffsets);
    }

    [Fact]
    public void ChangingTheInputsDoesNotChangeTheMatrix()
    {
        int[] offsets = [0, 1, 2];
        int[] columns = [1, 0];
        double[] values = [3, 4];
        var matrix = SparseMatrix.FromCompressedRows<double>(2, 2, offsets, columns, values);
        offsets[1] = columns[0] = 0;
        values[0] = -1;
        Assert.Equal(3, matrix[0, 1]);
        Assert.Equal(0, matrix[0, 0]);
    }

    [Fact]
    public void ReadsRowsAndSingleValues()
    {
        var matrix = Example();
        Assert.Equal([0, 3], matrix.RowColumns(2));
        Assert.Equal([1.0, -3], matrix.RowValues(2));
        Assert.Equal(0, matrix.RowColumns(1).Length);
        Assert.Equal(-3, matrix[2, 3]);
        Assert.Equal(0, matrix[2, 2]);
        Assert.Throws<ArgumentOutOfRangeException>("row", () => matrix[3, 0]);
        Assert.Throws<ArgumentOutOfRangeException>("row", () => matrix[-1, 0]);
        Assert.Throws<ArgumentOutOfRangeException>("column", () => matrix[0, 4]);
        Assert.Throws<ArgumentOutOfRangeException>("column", () => matrix[0, -1]);
        Assert.Throws<ArgumentOutOfRangeException>("row", () => matrix.RowColumns(3).Length);
        Assert.Throws<ArgumentOutOfRangeException>("row", () => matrix.RowValues(-1).Length);
    }

    [Fact]
    public void SelectsRowsInTheOrderGivenWithRepeats()
    {
        var selected = Example().SelectRows([2, 0, 2]);
        Assert.Equal([0, 2, 3, 5], selected.RowOffsets);
        Assert.Equal([0, 3, 1, 0, 3], selected.ColumnIndices);
        Assert.Equal([1.0, -3, 2, 1, -3], selected.Values);

        var none = Example().SelectRows([]);
        Assert.Equal((0, 4), (none.RowCount, none.ColumnCount));
        Assert.Throws<NumericsArgumentException>("rows", () => Example().SelectRows([0, 3]));
        Assert.Throws<NumericsArgumentException>("rows", () => Example().SelectRows([-1]));
    }

    [Fact]
    public void RefusesASelectionThatIsTooLargeBeforeItAllocates()
    {
        // 2,048 copies of a row with 2^20 entries need 2^31, which is more than an array can hold.
        var count = 1 << 20;
        var matrix = SparseMatrix.FromCompressedRows<float>(
            1, count, [0, count], Enumerable.Range(0, count).ToArray(), new float[count]);
        Assert.Throws<NumericsArgumentException>("rows", () => matrix.SelectRows(new int[2048]));
    }

    [Fact]
    public void RefusesCoordinatesThatDoNotFit()
    {
        Assert.Throws<ArgumentOutOfRangeException>("rowCount",
            () => SparseMatrix.FromCoordinates<double>(-1, 1, [], [], []));
        Assert.Throws<ArgumentOutOfRangeException>("rowCount",
            () => SparseMatrix.FromCoordinates<double>(int.MaxValue, 1, [], [], []));
        Assert.Throws<ArgumentOutOfRangeException>("columnCount",
            () => SparseMatrix.FromCoordinates<double>(1, -1, [], [], []));
        Assert.Throws<NumericsArgumentException>("rows",
            () => SparseMatrix.FromCoordinates<double>(2, 2, [0], [0, 1], [1, 2]));
        Assert.Throws<NumericsArgumentException>("columns",
            () => SparseMatrix.FromCoordinates<double>(2, 2, [0, 1], [0], [1, 2]));
        foreach (var index in new[] { -1, 2 })
        {
            Assert.Throws<NumericsArgumentException>("rows",
                () => SparseMatrix.FromCoordinates<double>(2, 9, [0, index], [0, 0], [1, 2]));
            Assert.Throws<NumericsArgumentException>("columns",
                () => SparseMatrix.FromCoordinates<double>(9, 2, [0, 0], [0, index], [1, 2]));
        }
    }

    [Theory]
    [InlineData("rowOffsets", new[] { 0, 2 }, new[] { 0, 1 })] // An offset is missing.
    [InlineData("rowOffsets", new[] { 1, 1, 2 }, new[] { 0, 1 })]
    [InlineData("rowOffsets", new[] { 0, 1, 1 }, new[] { 0, 1 })]
    [InlineData("rowOffsets", new[] { 0, 3, 2 }, new[] { 0, 1 })]
    [InlineData("rowOffsets", new[] { 0, -1, 2 }, new[] { 0, 1 })]
    [InlineData("columnIndices", new[] { 0, 1, 2 }, new[] { 0 })]
    [InlineData("columnIndices", new[] { 0, 1, 2 }, new[] { 0, 3 })]
    [InlineData("columnIndices", new[] { 0, 1, 2 }, new[] { -1, 0 })]
    [InlineData("columnIndices", new[] { 0, 2, 2 }, new[] { 1, 0 })]
    [InlineData("columnIndices", new[] { 0, 2, 2 }, new[] { 1, 1 })]
    public void RefusesCompressedRowsThatAreNotInOrder(string argument, int[] offsets, int[] columns)
    {
        Assert.Throws<NumericsArgumentException>(argument,
            () => SparseMatrix.FromCompressedRows<double>(2, 3, offsets, columns, [1, 2]));
    }

    [Fact]
    public void RefusesDenseInputThatIsNotAMatrixAndFactorsThatDoNotFit()
    {
        Assert.Throws<NumericsArgumentException>("matrix",
            () => SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>([1, 2])));
        Assert.Throws<NumericsArgumentException>("factors", () => Example().ScaleColumns([1, 2, 3]));
    }

    [Fact]
    public void MultipliesAVectorWithAndWithoutATranspose()
    {
        double[] output = [9, 9, 9, 9, 7];
        Matrix.MultiplyVector(Example(), [1, 2, 3, 4], output);
        Assert.Equal([4.0, 0, -11, 9, 7], output);
        Matrix.MultiplyVector(Example(), [1, 2, 3], output, 2, -1, transpose: true);
        Assert.Equal([2.0, 4, 11, -27, 7], output);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EntriesThatAreNotStoredAddNothing(bool transpose)
    {
        // Only the middle row and column of the stored matrix are empty.
        var matrix = SparseMatrix.FromCompressedRows<double>(3, 3, [0, 2, 2, 3], [0, 2, 0], [1, 2, 3]);
        var output = new double[3];
        Matrix.MultiplyVector(matrix, [1, double.NaN, 1], output, 1, 0, transpose);
        Assert.Equal(transpose ? [4.0, 0, 2] : [3.0, 0, 3], output);

        var product = new double[3];
        Matrix.Multiply(matrix, new ReadOnlyTensorSpan<double>([1, double.PositiveInfinity, 1], [3, 1]),
            new TensorSpan<double>(product, [3, 1]), 1, 0, transpose);
        Assert.Equal(output, product);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StoredZerosMultiplyNaN(bool transpose)
    {
        var matrix = SparseMatrix.FromCompressedRows<double>(1, 1, [0, 1], [0], [0]);
        var output = new double[1];
        Matrix.MultiplyVector(matrix, [double.NaN], output, 1, 0, transpose);
        Assert.Equal(double.NaN, output[0]);
        Matrix.Multiply(matrix, new ReadOnlyTensorSpan<double>([double.NaN], [1, 1]),
            new TensorSpan<double>(output, [1, 1]), 1, 0, transpose);
        Assert.Equal(double.NaN, output[0]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ZeroScalesSkipTheProductAndThePreviousOutput(bool transpose)
    {
        var matrix = SparseMatrix.FromCompressedRows<double>(2, 2, [0, 1, 2], [0, 1], [1, 1]);
        double[] nan = [double.NaN, double.NaN];
        foreach (var product in new[] { false, true })
        {
            double[] output = [2, 3];
            Multiply(matrix, nan, output, 0, 3, transpose, product);
            Assert.Equal([6.0, 9], output);
            output = [double.NaN, double.NaN];
            Multiply(matrix, [4, 5], output, 2, 0, transpose, product);
            Assert.Equal([8.0, 10], output);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EmptyDimensionsLeaveOnlyTheScaledOutput(bool transpose)
    {
        // The sums have no terms, so an infinite scale cannot turn them into NaN.
        var empty = transpose
            ? SparseMatrix.FromCoordinates<double>(0, 2, [], [], [])
            : SparseMatrix.FromCoordinates<double>(2, 0, [], [], []);
        foreach (var product in new[] { false, true })
        {
            double[] output = [2, 3];
            Multiply(empty, [], output, double.PositiveInfinity, 2, transpose, product);
            Assert.Equal([4.0, 6], output);
            Multiply(empty, [1, 2], [], 1, 0, !transpose, product);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MultipliesByAViewWithItsDimensionsExchanged(bool transpose)
    {
        // Each row of the storage is a column of the operand [1 4; 2 5; 3 6].
        double[] data = [1, 2, 3, 4, 5, 6];
        var right = new ReadOnlyTensorSpan<double>(data, [3, 2], [1, 3]);
        var matrix = transpose
            ? SparseMatrix.FromCompressedRows<double>(3, 2, [0, 1, 1, 2], [0, 1], [1, 2])
            : SparseMatrix.FromCompressedRows<double>(2, 3, [0, 1, 2], [0, 2], [1, 2]);
        var output = new double[4];
        Matrix.Multiply(matrix, right, new TensorSpan<double>(output, [2, 2]), 1, 0, transpose);
        Assert.Equal([1.0, 4, 6, 12], output);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MatchesTheDenseProductAcrossSeveralPanels(bool transpose)
    {
        var random = new Pcg64Dxsm(2612);
        const int M = 37, N = 53, K = 71;
        var dense = new double[M * N];
        for (var i = 0; i < 300; i++)
        {
            dense[random.NextInt32(dense.Length)] = 2 * random.NextDouble() - 1;
        }

        var (rows, inner) = transpose ? (N, M) : (M, N);
        var right = Enumerable.Range(0, inner * K).Select(_ => 2 * random.NextDouble() - 1).ToArray();
        var expected = Enumerable.Range(0, rows * K).Select(_ => 2 * random.NextDouble() - 1).ToArray();
        var actual = (double[])expected.Clone();
        var view = new ReadOnlyTensorSpan<double>(dense, [M, N]);
        var operand = new ReadOnlyTensorSpan<double>(right, [inner, K]);
        Matrix.Multiply(view, operand, new TensorSpan<double>(expected, [rows, K]), 1.5, -0.5, transpose);
        Matrix.Multiply(SparseMatrix.FromDense(view), operand, new TensorSpan<double>(actual, [rows, K]), 1.5, -0.5,
            transpose);
        Assert.All(expected.Zip(actual), e => Assert.Equal(e.First, e.Second, 1e-13));
    }

    [Theory]
    [InlineData(false, 1, 0)] // Each row is adjacent in memory.
    [InlineData(true, 1, 0)]
    [InlineData(false, 2, 1)] // Every other element of a row, with a gap after it.
    [InlineData(true, 2, 1)]
    public void MultipliesByAnOperandWiderThanTheWorkspace(bool transpose, int step, int gap)
    {
        // Two blocks of 1,024 columns and part of a third. The integers are small enough for the sums to be exact.
        const int K = 2051;
        var matrix = Example();
        var (rows, inner) = transpose ? (4, 3) : (3, 4);
        var stride = K * step + gap;
        var right = Enumerable.Range(0, inner * stride).Select(e => (double)(e * 37 % 101)).ToArray();
        var output = Enumerable.Range(0, rows * stride).Select(e => (double)(e % 7)).ToArray();
        var expected = (double[])output.Clone();
        for (var i = 0; i < rows; i++)
        {
            for (var j = 0; j < K; j++)
            {
                var sum = 0.0;
                for (var k = 0; k < inner; k++)
                {
                    sum += (transpose ? matrix[k, i] : matrix[i, k]) * right[k * stride + j * step];
                }

                expected[i * stride + j * step] = 2 * sum - expected[i * stride + j * step];
            }
        }

        Matrix.Multiply(matrix, new ReadOnlyTensorSpan<double>(right, [inner, K], [stride, step]),
            new TensorSpan<double>(output, [rows, K], [stride, step]), 2, -1, transpose);
        Assert.Equal(expected, output);
    }

    [Fact]
    public void RefusesProductsThatDoNotFit()
    {
        var matrix = Example();
        Assert.Throws<ArgumentNullException>("matrix",
            () => Matrix.MultiplyVector((SparseMatrix<double>)null!, [1], new double[1]));
        Assert.Throws<ArgumentNullException>("left", () => Matrix.Multiply((SparseMatrix<double>)null!,
            new ReadOnlyTensorSpan<double>([1], [1, 1]), new TensorSpan<double>(new double[1], [1, 1])));
        Assert.Throws<NumericsArgumentException>("vector",
            () => Matrix.MultiplyVector(matrix, [1, 2, 3], new double[3]));
        Assert.Throws<NumericsArgumentException>("vector",
            () => Matrix.MultiplyVector(matrix, [1, 2, 3, 4], new double[4], 1, 0, transpose: true));
        Assert.Throws<NumericsArgumentException>("destination",
            () => Matrix.MultiplyVector(matrix, [1, 2, 3, 4], new double[2]));
        Assert.Throws<NumericsArgumentException>("right", () => Matrix.Multiply(matrix,
            new ReadOnlyTensorSpan<double>([1, 2, 3], [3, 1]), new TensorSpan<double>(new double[3], [3, 1])));
        Assert.Throws<NumericsArgumentException>("destination", () => Matrix.Multiply(matrix,
            new ReadOnlyTensorSpan<double>([1, 2, 3, 4], [4, 1]), new TensorSpan<double>(new double[4], [4, 1])));
    }

    [Fact]
    public void RefusesTensorsWithMoreRowsOrColumnsThanAnIndexCanHold()
    {
        Assert.SkipUnless(nint.Size == 8, "A 32-bit process cannot describe a dimension this long.");

        // A stride of zero repeats one element, so these views need no storage.
        nint length = int.MaxValue;
        length++;
        double[] one = [1];
        Assert.Throws<NumericsArgumentException>("matrix",
            () => SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(one, [length, 1], [0, 0])));
        Assert.Throws<NumericsArgumentException>("matrix",
            () => SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(one, [1, length], [0, 0])));
        Assert.Throws<NumericsArgumentException>("matrix",
            () => SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(one, [Array.MaxLength, 1], [0, 0])));
        Assert.Throws<NumericsArgumentException>("matrix",
            () => SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(one, [1, int.MaxValue], [0, 0])));
        Assert.Throws<NumericsArgumentException>("matrix",
            () => SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(Array.Empty<double>(), [length, 0])));
        Assert.Throws<NumericsArgumentException>("right", () => Matrix.Multiply(Example(),
            new ReadOnlyTensorSpan<double>(one, [length, 1], [0, 0]), new TensorSpan<double>(new double[3], [3, 1])));
        Assert.Throws<NumericsArgumentException>("right", () => Matrix.Multiply(Example(),
            new ReadOnlyTensorSpan<double>(one, [4, length], [0, 0]), new TensorSpan<double>(new double[3], [3, 1])));
    }

    [Fact]
    public void ANewExpressionForTheLeftOperandIsStillATensor()
    {
        // It converts to any type, so without a priority the compiler prefers the overloads for a sparse matrix.
        double[] left = [1, 2, 3, 4];
        double[] right = [1, 0, 0, 1];
        var product = new double[4];
        Matrix.Multiply<double>(new(left, [2, 2]), new(right, [2, 2]), new(product, [2, 2]));
        Assert.Equal([1.0, 2, 3, 4], product);
        Matrix.Multiply<double>(new(left, [2, 2]), new(right, [2, 2]), new(product, [2, 2]), 1, 0, transposeLeft: true);
        Assert.Equal([1.0, 3, 2, 4], product);

        var output = new double[2];
        Matrix.MultiplyVector<double>(new(left, [2, 2]), [1, 1], output);
        Assert.Equal([3.0, 7], output);
        Matrix.MultiplyVector<double>(new(left, [2, 2]), [1, 1], output, 1, 0, transpose: true);
        Assert.Equal([4.0, 6], output);
    }

    [Fact]
    public void RefusesOutputThatOverlapsTheOtherOperand()
    {
        var matrix = SparseMatrix.FromCompressedRows<double>(2, 2, [0, 1, 2], [0, 1], [1, 1]);
        double[] data = [1, 2, 3, 4];
        Assert.Throws<NumericsArgumentException>("destination",
            () => Matrix.MultiplyVector(matrix, data.AsSpan(0, 2), data.AsSpan(1, 2)));
        Assert.Throws<NumericsArgumentException>("destination", () => Matrix.Multiply(matrix,
            new ReadOnlyTensorSpan<double>(data, [2, 2]), new TensorSpan<double>(data, [2, 2])));
        Assert.Equal([1.0, 2, 3, 4], data);

        // Separate columns of the same storage do not overlap.
        Matrix.Multiply(matrix, new ReadOnlyTensorSpan<double>(data, [2, 1], [2, 0]),
            new TensorSpan<double>(data.AsSpan(1), [2, 1], [2, 0]));
        Assert.Equal([1.0, 1, 3, 3], data);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ProductsDoNotAllocate(bool transpose)
    {
        var matrix = SparseMatrix.FromCompressedRows<double>(2, 2, [0, 1, 2], [0, 1], [1, 1]);
        double[] input = [1, 2];
        double[] output = [3, 4];
        foreach (var product in new[] { false, true })
        {
            Assert.Equal(0, AllocationCounter.Allocated(() =>
            {
                Multiply(matrix, input, output, 1, 1, transpose, product);
                return output;
            }));
        }
    }

    private static void Multiply(SparseMatrix<double> matrix, double[] input, double[] output, double alpha,
        double beta, bool transpose, bool product)
    {
        if (product)
        {
            Matrix.Multiply(matrix, new ReadOnlyTensorSpan<double>(input, [input.Length, 1]),
                new TensorSpan<double>(output, [output.Length, 1]), alpha, beta, transpose);
        }
        else
        {
            Matrix.MultiplyVector(matrix, input, output, alpha, beta, transpose);
        }
    }
}
