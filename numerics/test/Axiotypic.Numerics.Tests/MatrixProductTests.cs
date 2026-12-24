// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public sealed class MatrixProductTests
{
    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(3, 2, 17)]
    [InlineData(4, 7, 32)]
    [InlineData(5, 8, 16)]
    [InlineData(6, 11, 37)]
    [InlineData(7, 2, 18)]
    [InlineData(9, 13, 19)]
    public void DenseProductsHandleAllTransposesAndTileRemainders(int rows, int inner, int columns)
    {
        foreach (var transposeLeft in new[] { false, true })
        {
            foreach (var transposeRight in new[] { false, true })
            {
                CheckDenseProduct<double>(rows, inner, columns, transposeLeft, transposeRight);
                CheckDenseProduct<float>(rows, inner, columns, transposeLeft, transposeRight);
            }
        }
    }

    private static void CheckDenseProduct<T>(int rows, int inner, int columns, bool transposeLeft, bool transposeRight)
        where T : struct, IFloatingPointIeee754<T>
    {
        var a = new T[rows * inner];
        var b = new T[inner * columns];
        for (var k = 0; k < inner; k++)
        {
            for (var i = 0; i < rows; i++)
            {
                a[transposeLeft ? k * rows + i : i * inner + k] = T.CreateChecked(i - k);
            }

            for (var j = 0; j < columns; j++)
            {
                b[transposeRight ? j * inner + k : k * columns + j] = T.CreateChecked(j + 2 * k);
            }
        }

        var left = new ReadOnlyTensorSpan<T>(a, transposeLeft ? [inner, rows] : [rows, inner]);
        var right = new ReadOnlyTensorSpan<T>(b, transposeRight ? [columns, inner] : [inner, columns]);
        var output = new T[rows * (columns + 2)];
        Array.Fill(output, T.NaN);
        var result = new TensorSpan<T>(output, [rows, columns], [rows == 1 ? 0 : columns + 2, columns == 1 ? 0 : 1]);

        Matrix.Multiply(left, right, result, T.One, T.Zero, transposeLeft, transposeRight);
        // The unscaled product P is now the initial destination for 3P - 2P.
        Matrix.Multiply(left, right, result, T.CreateChecked(3), T.CreateChecked(-2), transposeLeft, transposeRight);
        var sumK = inner * (inner - 1) / 2;
        var sumSquares = inner * (inner - 1) * (2 * inner - 1) / 6;
        for (var i = 0; i < rows; i++)
        {
            for (var j = 0; j < columns; j++)
            {
                // Sum of (i - k)(j + 2k) for k = 0, ..., inner - 1.
                var expected = inner * i * j + (2 * i - j) * sumK - 2 * sumSquares;
                Assert.Equal(T.CreateChecked(expected), result[i, j]);
            }

            Assert.True(T.IsNaN(output[i * (columns + 2) + columns]));
            Assert.True(T.IsNaN(output[i * (columns + 2) + columns + 1]));
        }
    }

    [Fact]
    public void PaddedTilesAndTransposedViewsIgnorePoisonedPadding()
    {
        const int Rows = 7;
        const int Columns = 35;
        const int Pitch = Columns + 3;
        var a = new double[Rows * 5];
        var b = new double[Pitch * 2];
        var c = new double[Pitch * Rows];
        Array.Fill(a, double.NaN);
        Array.Fill(b, double.NaN);
        Array.Fill(c, double.NaN);
        for (var i = 0; i < Rows; i++)
        {
            a[i * 5] = 2 * i;
            a[i * 5 + 2] = -3;
        }

        for (var j = 0; j < Columns; j++)
        {
            b[j] = j;
            b[Pitch + j] = 1;
        }

        var left = new ReadOnlyTensorSpan<double>(a, [Rows, 2], [5, 2]);
        var right = new ReadOnlyTensorSpan<double>(b, [2, Columns], [Pitch, 1]);
        var transposed = new ReadOnlyTensorSpan<double>(b, [Columns, 2], [1, Pitch]);
        var output = new TensorSpan<double>(c, [Rows, Columns], [Pitch, 1]);
        Matrix.Multiply(left, right, output);
        Matrix.Multiply(left, transposed, output, 2, -1, transposeRight: true);
        for (var i = 0; i < Rows; i++)
        {
            for (var j = 0; j < Columns; j++)
            {
                Assert.Equal(2 * i * j - 3, output[i, j]);
            }

            Assert.True(double.IsNaN(c[i * Pitch + Columns]));
        }
    }

    [Theory]
    [InlineData(5, 1)]
    [InlineData(5, 3)]
    [InlineData(5, 32)]
    [InlineData(5, 70)]
    [InlineData(2049, 3)]
    public void StridedOperandsOfAnyShapeMatchTheScalarProduct(int inner, int columns)
    {
        // Every second element of each view is padding. Small integers keep every sum exact.
        const int Rows = 3;
        var a = new double[2 * Rows * inner];
        var b = new double[2 * inner * columns];
        var c = new double[2 * Rows * columns];
        Array.Fill(a, double.NaN);
        Array.Fill(b, double.NaN);
        Array.Fill(c, double.NaN);
        nint step = columns == 1 ? 0 : 2;
        var left = new TensorSpan<double>(a, [Rows, inner], [2 * inner, 2]);
        var right = new TensorSpan<double>(b, [inner, columns], [2 * columns, step]);
        var output = new TensorSpan<double>(c, [Rows, columns], [2 * columns, step]);
        for (var k = 0; k < inner; k++)
        {
            for (var i = 0; i < Rows; i++)
            {
                left[i, k] = i - 2 * k;
            }

            for (var j = 0; j < columns; j++)
            {
                right[k, j] = 3 * k - j;
            }
        }

        Matrix.Multiply<double>(left, right, output);
        Matrix.Multiply<double>(left, right, output, 3, -1);
        for (var i = 0; i < Rows; i++)
        {
            for (var j = 0; j < columns; j++)
            {
                var sum = 0.0;
                for (var k = 0; k < inner; k++)
                {
                    sum += (i - 2 * k) * (3 * k - j);
                }

                Assert.Equal(2 * sum, output[i, j]);
                Assert.True(double.IsNaN(c[2 * (i * columns + j) + 1]));
            }
        }
    }

    // A single row is too few to copy the right operand for. In each case it also has at least 32 products left after
    // the whole vectors of columns, because a scalar loop, which rounds in another way, computes fewer.
    [Theory]
    // On each side of the 16 rows and the 32 terms from which the dense kernel copies the right operand.
    [InlineData(15, 64, 37, 2100)]
    [InlineData(16, 64, 37, 2100)]
    [InlineData(19, 64, 37, 2100)]
    [InlineData(19, 64, 37, 40)]
    [InlineData(17, 31, 70, 4500)]
    [InlineData(17, 32, 70, 4500)]
    [InlineData(17, 32, 3, 4500)]
    // On each side of the four vectors of columns from which it also copies a transposed left operand. A vector has
    // 16, 32 or 64 bytes.
    [InlineData(18, 40, 7, 9)]
    [InlineData(18, 40, 8, 9)]
    [InlineData(18, 40, 15, 17)]
    [InlineData(18, 40, 16, 17)]
    [InlineData(18, 40, 31, 33)]
    [InlineData(18, 40, 32, 33)]
    [InlineData(18, 40, 64, 65)]
    // On each side of the megabyte from which it copies only the right operand for fewer vectors of columns.
    [InlineData(19, 64, 7, 2000)]
    [InlineData(19, 64, 7, 2100)]
    [InlineData(19, 64, 15, 2100)]
    // Too many terms to copy 32 columns at a time.
    [InlineData(17, 9000, 35, 37)]
    [InlineData(17, 33000, 8, 9)]
    // On each side of the 32 rows of a transposed right operand that are read at a time.
    [InlineData(5, 37, 31, 40)]
    [InlineData(5, 37, 32, 40)]
    [InlineData(5, 37, 33, 40)]
    [InlineData(5, 37, 65, 70)]
    public void ProductsMatchTheProductsOfTheirRowsExactly(int rows, int inner, int columns, int pitch)
    {
        foreach (var transposeLeft in new[] { false, true })
        {
            foreach (var transposeRight in new[] { false, true })
            {
                // The pitch gives each type the same size in bytes.
                CheckRows<double>(rows, inner, columns, pitch, transposeLeft, transposeRight);
                CheckRows<float>(rows, inner, columns, 2 * pitch, transposeLeft, transposeRight);
                if (inner <= 64)
                {
                    CheckRows<Half>(rows, inner, columns, 4 * pitch, transposeLeft, transposeRight);
                }
            }
        }
    }

    private static void CheckRows<T>(int rows, int inner, int columns, int pitch, bool transposeLeft,
        bool transposeRight) where T : struct, IFloatingPointIeee754<T>
    {
        var rng = new Pcg64Dxsm(77);
        var rightPitch = transposeRight ? inner + 3 : pitch;
        var a = new T[rows * inner];
        var b = new T[(transposeRight ? columns : inner) * rightPitch];
        Array.Fill(b, T.NaN);
        for (var k = 0; k < a.Length; k++)
        {
            a[k] = T.CreateChecked(2 * rng.NextDouble() - 1);
        }

        for (var k = 0; k < inner; k++)
        {
            for (var j = 0; j < columns; j++)
            {
                b[transposeRight ? j * rightPitch + k : k * rightPitch + j] = T.CreateChecked(2 * rng.NextDouble() - 1);
            }
        }

        var left = new ReadOnlyTensorSpan<T>(a, transposeLeft ? [inner, rows] : [rows, inner]);
        var right = new ReadOnlyTensorSpan<T>(b, transposeRight ? [columns, inner] : [inner, columns], [rightPitch, 1]);
        foreach (var beta in new[] { T.Zero, T.CreateChecked(-0.7) })
        {
            // Padding stays unread and unwritten. A zero scale ignores the previous output.
            var whole = new T[rows * (columns + 1)];
            Array.Fill(whole, T.NaN);
            if (beta != T.Zero)
            {
                for (var i = 0; i < rows; i++)
                {
                    whole.AsSpan(i * (columns + 1), columns).Fill(T.CreateChecked(i + 0.3));
                }
            }

            var parts = (T[])whole.Clone();
            var alpha = T.CreateChecked(1.3);
            Matrix.Multiply(left, right, new TensorSpan<T>(whole, [rows, columns], [columns + 1, 1]), alpha, beta,
                transposeLeft, transposeRight);
            for (var i = 0; i < rows; i++)
            {
                var row = transposeLeft ? left[.., i..(i + 1)] : left[i..(i + 1), ..];
                Matrix.Multiply(row, right, new TensorSpan<T>(parts.AsSpan(i * (columns + 1), columns), [1, columns]),
                    alpha, beta, transposeLeft, transposeRight);
                Assert.True(T.IsNaN(whole[i * (columns + 1) + columns]));
                Assert.False(T.IsNaN(whole[i * (columns + 1)]));
            }

            Assert.Equal(parts, whole);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NonfiniteEntriesReachOnlyTheirOwnRowsAndColumns(bool transposeLeft)
    {
        // Large enough to copy both operands. The last row is one that no group of four holds.
        const int Rows = 17;
        const int Inner = 40;
        const int Columns = 32;
        var a = new double[Rows * Inner];
        var b = new double[Inner * Columns];
        Array.Fill(a, 1);
        Array.Fill(b, 1);
        void SetLeft(int i, int k, double value) => a[transposeLeft ? k * Rows + i : i * Inner + k] = value;
        SetLeft(2, 39, double.PositiveInfinity);
        SetLeft(5, 0, double.NaN);
        SetLeft(16, 7, double.NegativeInfinity);
        b[7 * Columns + 9] = 0;
        b[39 * Columns + 31] = double.NaN;
        var c = new double[Rows * Columns];
        Matrix.Multiply(new ReadOnlyTensorSpan<double>(a, transposeLeft ? [Inner, Rows] : [Rows, Inner]),
            new ReadOnlyTensorSpan<double>(b, [Inner, Columns]), new TensorSpan<double>(c, [Rows, Columns]), 2, 0,
            transposeLeft);
        for (var i = 0; i < Rows; i++)
        {
            for (var j = 0; j < Columns; j++)
            {
                // Minus infinity times zero is NaN.
                var expected = i == 5 || j == 31 || (i == 16 && j == 9) ? double.NaN
                    : i == 2 ? double.PositiveInfinity
                    : i == 16 ? double.NegativeInfinity
                    : j == 9 ? 2 * (Inner - 1) : 2 * Inner;
                Assert.Equal(expected, c[i * Columns + j]);
            }
        }
    }

    [Fact]
    public void ARightOperandThatRepeatsOneRowIsNotCopied()
    {
        // The left operand repeats a row as well, but the elements of the row are adjacent.
        const int Rows = 18;
        const int Inner = 1 << 20;
        const int Columns = 8;
        var a = new double[Inner];
        Array.Fill(a, 1);
        double[] b = [1, 2, 3, 4, 5, 6, 7, 8];
        var c = new double[Rows * Columns];
        var before = AllocationCounter.Start();
        Matrix.Multiply(new ReadOnlyTensorSpan<double>(a, [Rows, Inner], [0, 1]),
            new ReadOnlyTensorSpan<double>(b, [Inner, Columns], [0, 1]), new TensorSpan<double>(c, [Rows, Columns]));

        // A copy for one vector of columns would take at least 16 MB.
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 1 << 20);
        for (var k = 0; k < c.Length; k++)
        {
            Assert.Equal((double)Inner * b[k % Columns], c[k]);
        }
    }

    [Fact]
    public void ARepeatedProductThatCopiesBothOperandsAllocatesNothing()
    {
        const int Order = 64;
        var a = new double[Order * Order];
        var c = new double[Order * Order];
        Assert.Equal(0, AllocationCounter.Allocated(() =>
        {
            Matrix.Multiply(new ReadOnlyTensorSpan<double>(a, [Order, Order]),
                new ReadOnlyTensorSpan<double>(a, [Order, Order]), new TensorSpan<double>(c, [Order, Order]), 1, 0,
                transposeLeft: true);
            return c;
        }));
    }

    [Fact]
    public void StridedAndBroadcastViewsUseOnlyTheLogicalEntries()
    {
        var left = new ReadOnlyTensorSpan<double>([1, 99, 2, 99, 99, 3, 99, 4], [2, 2], [5, 2]);
        var right = new ReadOnlyTensorSpan<double>([1, 2, 3], [2, 3], [0, 1]);
        double[] data = [2, 2, 99, 2, 2, 99, 2, 2];
        var result = new TensorSpan<double>(data, [2, 3], [1, 3]);
        Matrix.Multiply(left, right, result, 2, -1, transposeLeft: true);
        Assert.Equal([6, 10, 99, 14, 22, 99, 22, 34], data);
    }

    [Fact]
    public void VectorProductsRespectTransposeAndUnusedDestinationSuffix()
    {
        var matrix = new ReadOnlyTensorSpan<float>([1, 2, 3, 99, 4, 5, 6], [2, 3], [4, 1]);
        float[] output = [float.NaN, float.NaN, 7, 13];
        Matrix.MultiplyVector(matrix, [1, -2, 3], output);
        Assert.Equal([6, 12, 7, 13], output);
        Matrix.MultiplyVector(matrix, [2, 1], output, 2, -1, transpose: true);
        Assert.Equal([6, 6, 17, 13], output);
        var strided = new ReadOnlyTensorSpan<float>([1, 4, 2, 5, 3, 6], [2, 3], [1, 2]);
        Matrix.MultiplyVector(strided, [1, -2, 3], output);
        Assert.Equal([6, 12, 17, 13], output);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(8)]
    [InlineData(19)]
    public void VectorProductsAgreeForEitherStorageOrder(int columns)
    {
        // Read one matrix by its adjacent rows, and its transpose by adjacent columns.
        const int Rows = 6;
        var pitch = columns + 1;
        var data = new double[Rows * pitch];
        Array.Fill(data, double.NaN);
        double[] weights = [2, -1, 0, 3, 1, -2];
        var expected = new double[columns];
        for (var i = 0; i < Rows; i++)
        {
            for (var j = 0; j < columns; j++)
            {
                data[i * pitch + j] = 2 * i * i - 3 * j;
                expected[j] += weights[i] * data[i * pitch + j];
            }
        }

        var matrix = new ReadOnlyTensorSpan<double>(data, [Rows, columns], [pitch, 1]);
        var transposed = new ReadOnlyTensorSpan<double>(data, [columns, Rows], [1, pitch]);
        foreach (var beta in new[] { 0.0, -2.0 })
        {
            var x = Enumerable.Range(0, columns + 1).Select(j => (double)j).ToArray();
            var y = x.ToArray();
            Matrix.MultiplyVector(matrix, weights, x, 3, beta, transpose: true);
            Matrix.MultiplyVector(transposed, weights, y, 3, beta);
            for (var j = 0; j < columns; j++)
            {
                Assert.Equal(3 * expected[j] + beta * j, x[j]);
            }

            // The element after the result is unused.
            Assert.Equal(columns, x[columns]);
            Assert.Equal(x, y);
        }
    }

    [Fact]
    public void ZeroCoefficientsSkipNonfiniteValues()
    {
        var matrix = new ReadOnlyTensorSpan<double>([double.PositiveInfinity, double.NaN], [2, 1]);
        var right = new ReadOnlyTensorSpan<double>([1], [1, 1]);
        double[] data = [double.NaN, double.NaN];
        var result = new TensorSpan<double>(data, [2, 1]);
        Matrix.Multiply(matrix, right, result, 0, 0);
        Assert.Equal([0, 0], data);
        data[0] = 3;
        Matrix.Multiply(matrix, right, result, 0, -2);
        Assert.Equal([-6, 0], data);
        Matrix.MultiplyVector(matrix, [double.NaN], data, 0, 3);
        Assert.Equal([-18, 0], data);
        Matrix.MultiplyVector(matrix, [double.NaN], data, 0, 0);
        Assert.Equal([0, 0], data);
        Matrix.Multiply(matrix, right, result);
        Assert.Equal(double.PositiveInfinity, data[0]);
        Assert.True(double.IsNaN(data[1]));
    }

    [Fact]
    public void ScaleIsAppliedAfterTheDotProduct()
    {
        var tiny = Math.ScaleB(1, -1000);
        var huge = Math.ScaleB(1, 1000);
        var left = new ReadOnlyTensorSpan<double>([tiny, huge], [2, 1]);
        var right = new ReadOnlyTensorSpan<double>([huge, tiny], [1, 2]);
        var data = new double[4];
        var result = new TensorSpan<double>(data, [2, 2]);
        Matrix.Multiply(left, right, result, tiny, 0);
        Assert.Equal(tiny, data[0]);
        Matrix.MultiplyVector(left, [tiny], data, huge, 0);
        Assert.Equal(huge, data[1]);
    }

    [Fact]
    public void ProductsHandleHalfPrecision()
    {
        var left = new ReadOnlyTensorSpan<Half>([(Half)1, (Half)2], [1, 2]);
        var right = new ReadOnlyTensorSpan<Half>([(Half)3, (Half)4], [2, 1]);
        var data = new Half[1];
        Matrix.Multiply(left, right, new TensorSpan<Half>(data, [1, 1]));
        Assert.Equal((Half)11, data[0]);
        Matrix.MultiplyVector(left, [(Half)1, (Half)3], data);
        Assert.Equal((Half)7, data[0]);
    }

    [Fact]
    public void EmptyInnerDimensionOnlyScalesTheDestination()
    {
        var left = new ReadOnlyTensorSpan<double>(Array.Empty<double>(), [2, 0]);
        var right = new ReadOnlyTensorSpan<double>(Array.Empty<double>(), [0, 2]);
        double[] data = [1, 2, 3, 4];
        var result = new TensorSpan<double>(data, [2, 2]);
        Matrix.Multiply(left, right, result, double.NaN, -2);
        Assert.Equal([-2, -4, -6, -8], data);
        Matrix.MultiplyVector(left, [], data, double.PositiveInfinity, 0);
        Assert.Equal([0, 0, -6, -8], data);
        Matrix.Multiply(left, right, result);
        Assert.Equal([0, 0, 0, 0], data);
        Matrix.Multiply(right, left, new TensorSpan<double>(Array.Empty<double>(), [0, 0]));
        Matrix.MultiplyVector(right, [1, 2], []);
    }

    [Fact]
    public void DisjointViewsCanShareAnArray()
    {
        double[] data = [1, 2, 0, 0, 3, 4, 0, 0];
        var matrix = new ReadOnlyTensorSpan<double>(data, [2, 2], [4, 1]);
        var result = new TensorSpan<double>(data.AsSpan(2), [2, 2], [4, 1]);
        Matrix.Multiply(matrix, matrix, result);
        Assert.Equal([1, 2, 7, 10, 3, 4, 15, 22], data);
        Matrix.MultiplyVector(matrix, [2, 3], data.AsSpan(2, 2));
        Assert.Equal([1, 2, 8, 18, 3, 4, 15, 22], data);
    }

    [Fact]
    public void RejectsOverlappingProductsBeforeWriting()
    {
        double[] data = [1, 2, 3, 4, 5, 6];
        var rhs = new double[4];
        Assert.Throws<NumericsArgumentException>("destination", () => Matrix.Multiply(
            new ReadOnlyTensorSpan<double>(data, [2, 2]), new ReadOnlyTensorSpan<double>(rhs, [2, 2]),
            new TensorSpan<double>(data.AsSpan(2), [2, 2])));
        Assert.Throws<NumericsArgumentException>("destination", () => Matrix.Multiply(
            new ReadOnlyTensorSpan<double>(rhs, [2, 2]), new ReadOnlyTensorSpan<double>(data, [2, 2]),
            new TensorSpan<double>(data, [2, 2]), 0, 0));
        Assert.Throws<NumericsArgumentException>("destination", () => Matrix.MultiplyVector(
            new ReadOnlyTensorSpan<double>(data, [2, 2]), [1, 2], data.AsSpan(3)));
        Assert.Throws<NumericsArgumentException>("destination", () => Matrix.MultiplyVector(
            new ReadOnlyTensorSpan<double>(rhs, [2, 2]), data.AsSpan(0, 2), data.AsSpan(1, 2)));
        Assert.Equal([1, 2, 3, 4, 5, 6], data);
    }

    [Fact]
    public void InvalidRanksShapesLengthsAndBroadcastOutputsFailBeforeWriting()
    {
        double[] data = [1, 2, 3, 4];
        Assert.Throws<NumericsArgumentException>("left", () => Matrix.Multiply(
            new ReadOnlyTensorSpan<double>([1, 2]), new ReadOnlyTensorSpan<double>([1, 2], [2, 1]),
            new TensorSpan<double>(data, [1, 1])));
        Assert.Throws<NumericsArgumentException>("right", () => Matrix.Multiply(
            new ReadOnlyTensorSpan<double>([1, 2], [1, 2]), new ReadOnlyTensorSpan<double>([1, 2], [1, 2]),
            new TensorSpan<double>(data, [1, 2])));
        Assert.Throws<NumericsArgumentException>("destination", () => Matrix.Multiply(
            new ReadOnlyTensorSpan<double>([1, 2], [2, 1]), new ReadOnlyTensorSpan<double>([1, 2], [1, 2]),
            new TensorSpan<double>(data, [4])));
        Assert.Throws<NumericsArgumentException>("destination", () => Matrix.Multiply(
            new ReadOnlyTensorSpan<double>([1, 2], [2, 1]), new ReadOnlyTensorSpan<double>([1, 2], [1, 2]),
            new TensorSpan<double>(data, [2, 2], [0, 1])));
        Assert.Throws<NumericsArgumentException>("vector", () => Matrix.MultiplyVector(
            new ReadOnlyTensorSpan<double>([1, 2], [2, 1]), [1, 2], data));
        Assert.Throws<NumericsArgumentException>("destination", () => Matrix.MultiplyVector(
            new ReadOnlyTensorSpan<double>([1, 2], [2, 1]), [1], data.AsSpan(0, 1)));
        Assert.Equal([1, 2, 3, 4], data);
    }
}
