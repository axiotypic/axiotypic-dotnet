// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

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
    [InlineData(1025, 33)]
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
        var dense = new double[Rows * columns];
        var contiguous = new TensorSpan<double>(dense, [Rows, columns]);
        Matrix.Multiply<double>(left, right, contiguous, 2, 0);
        var transposed = new TensorSpan<double>(new double[Rows * columns], [Rows, columns], [1, columns == 1 ? 0 : Rows]);
        Matrix.Multiply<double>(left, right, transposed, 2, 0);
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
                Assert.Equal(output[i, j], contiguous[i, j]);
                Assert.Equal(output[i, j], transposed[i, j]);
                Assert.True(double.IsNaN(c[2 * (i * columns + j) + 1]));
            }
        }
    }

    // A single row is too few to copy the right operand for, so it takes the simpler loop. The entries are small whole
    // numbers, for which each sum is exact however it is rounded or split.
    [Theory]
    // On each side of the 16 rows, the 32 terms and the 10,000 products from which the kernel works in blocks.
    [InlineData(15, 64, 37, 2100)]
    [InlineData(16, 64, 37, 2100)]
    [InlineData(19, 64, 37, 40)]
    [InlineData(17, 31, 70, 4500)]
    [InlineData(17, 32, 70, 4500)]
    [InlineData(17, 32, 18, 20)]
    [InlineData(17, 32, 19, 20)]
    // One to seven vectors of columns, whole or not, with 16, 32 or 64 bytes in each. A tile takes three.
    [InlineData(18, 140, 3, 9)]
    [InlineData(18, 140, 5, 9)]
    [InlineData(18, 140, 8, 9)]
    [InlineData(18, 140, 9, 2100)]
    [InlineData(18, 140, 12, 17)]
    [InlineData(18, 140, 16, 17)]
    [InlineData(18, 140, 24, 33)]
    [InlineData(18, 140, 25, 33)]
    [InlineData(18, 140, 32, 33)]
    [InlineData(18, 140, 47, 49)]
    [InlineData(18, 140, 48, 49)]
    [InlineData(18, 140, 56, 57)]
    // On each side of a block of 128 terms, of 64 or 512 rows, and of at most 256 columns.
    [InlineData(16, 128, 10, 11)]
    [InlineData(16, 129, 10, 11)]
    [InlineData(16, 257, 10, 11)]
    [InlineData(64, 130, 25, 26)]
    [InlineData(65, 130, 25, 26)]
    [InlineData(512, 130, 10, 11)]
    [InlineData(515, 130, 10, 11)]
    // Later rows use the same copied columns again if one block holds all the terms.
    [InlineData(515, 128, 17, 18)]
    [InlineData(17, 130, 240, 241)]
    [InlineData(17, 130, 257, 260)]
    [InlineData(17, 9000, 35, 37)]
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
            a[k] = T.CreateChecked(Math.Floor(7 * rng.NextDouble()) - 3);
        }

        for (var k = 0; k < inner; k++)
        {
            for (var j = 0; j < columns; j++)
            {
                b[transposeRight ? j * rightPitch + k : k * rightPitch + j] =
                    T.CreateChecked(Math.Floor(7 * rng.NextDouble()) - 3);
            }
        }

        var left = new ReadOnlyTensorSpan<T>(a, transposeLeft ? [inner, rows] : [rows, inner]);
        var right = new ReadOnlyTensorSpan<T>(b, transposeRight ? [columns, inner] : [inner, columns], [rightPitch, 1]);
        foreach (var beta in new[] { T.Zero, T.CreateChecked(-3) })
        {
            // Padding stays unread and unwritten. A zero scale ignores the previous output.
            var whole = new T[rows * (columns + 1)];
            Array.Fill(whole, T.NaN);
            if (beta != T.Zero)
            {
                for (var i = 0; i < rows; i++)
                {
                    whole.AsSpan(i * (columns + 1), columns).Fill(T.CreateChecked(i % 7));
                }
            }

            var parts = (T[])whole.Clone();
            var alpha = T.CreateChecked(2);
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
        // Large enough to split each sum in two. The last row is one that no group of four holds, and the last columns
        // do not fill a vector.
        const int Rows = 17;
        const int Inner = 140;
        const int Columns = 34;
        var a = new double[Rows * Inner];
        var b = new double[Inner * Columns];
        Array.Fill(a, 1);
        Array.Fill(b, 1);
        void SetLeft(int i, int k, double value) => a[transposeLeft ? k * Rows + i : i * Inner + k] = value;
        SetLeft(2, 139, double.PositiveInfinity);
        SetLeft(5, 0, double.NaN);
        SetLeft(16, 7, double.NegativeInfinity);
        b[7 * Columns + 9] = 0;
        b[139 * Columns + 33] = double.NaN;
        var c = new double[Rows * Columns];
        Matrix.Multiply(new ReadOnlyTensorSpan<double>(a, transposeLeft ? [Inner, Rows] : [Rows, Inner]),
            new ReadOnlyTensorSpan<double>(b, [Inner, Columns]), new TensorSpan<double>(c, [Rows, Columns]), 2, 0,
            transposeLeft);
        for (var i = 0; i < Rows; i++)
        {
            for (var j = 0; j < Columns; j++)
            {
                // Minus infinity times zero is NaN.
                var expected = i == 5 || j == 33 || (i == 16 && j == 9) ? double.NaN
                    : i == 2 ? double.PositiveInfinity
                    : i == 16 ? double.NegativeInfinity
                    : j == 9 ? 2 * (Inner - 1) : 2 * Inner;
                Assert.Equal(expected, c[i * Columns + j]);
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALongSumIsScaledOnlyWhenItIsComplete(bool transposeLeft)
    {
        // The first 150 terms of each sum are 1 and the next 149 are -1. A part of the sum times alpha overflows.
        const int Rows = 18;
        const int Inner = 299;
        const int Columns = 34;
        var alpha = Math.ScaleB(1, 1020);
        var a = new double[Rows * Inner];
        var b = new double[Inner * Columns];
        Array.Fill(b, 1);
        for (var i = 0; i < Rows; i++)
        {
            for (var k = 0; k < Inner; k++)
            {
                a[transposeLeft ? k * Rows + i : i * Inner + k] = k < 150 ? 1 : -1;
            }
        }

        var c = new double[Rows * Columns];
        Array.Fill(c, alpha);
        Matrix.Multiply(new ReadOnlyTensorSpan<double>(a, transposeLeft ? [Inner, Rows] : [Rows, Inner]),
            new ReadOnlyTensorSpan<double>(b, [Inner, Columns]), new TensorSpan<double>(c, [Rows, Columns]), alpha, 3,
            transposeLeft);
        Assert.All(c, value => Assert.Equal(4 * alpha, value));
    }

    [Theory]
    [InlineData(20, 40, 5)]
    [InlineData(70, 300, 50)]
    public void ProductsOfFractionsAgreeWithFusedScalarSums(int rows, int inner, int columns)
    {
        CheckFractions<double>(rows, inner, columns, Math.ScaleB(1, -53));
        CheckFractions<float>(rows, inner, columns, Math.ScaleB(1, -24));
    }

    private static void CheckFractions<T>(int rows, int inner, int columns, double unit)
        where T : struct, IFloatingPointIeee754<T>
    {
        var rng = new Pcg64Dxsm(78);
        var a = Enumerable.Range(0, rows * inner).Select(_ => T.CreateChecked(rng.NextDouble())).ToArray();
        var b = Enumerable.Range(0, inner * columns).Select(_ => T.CreateChecked(rng.NextDouble())).ToArray();
        var c = new T[rows * columns];
        Matrix.Multiply(new ReadOnlyTensorSpan<T>(a, [rows, inner]), new ReadOnlyTensorSpan<T>(b, [inner, columns]),
            new TensorSpan<T>(c, [rows, columns]));
        for (var i = 0; i < rows; i++)
        {
            for (var j = 0; j < columns; j++)
            {
                var expected = 0.0;
                for (var k = 0; k < inner; k++)
                {
                    expected = Math.FusedMultiplyAdd(double.CreateChecked(a[i * inner + k]),
                        double.CreateChecked(b[k * columns + j]), expected);
                }

                // Each of the two sums of positive terms has a relative error of at most about inner units.
                Assert.InRange(double.CreateChecked(c[i * columns + j]), expected * (1 - 3 * inner * unit),
                    expected * (1 + 3 * inner * unit));
            }
        }
    }

    [Fact]
    public void MemoryDoesNotGrowWithTheNumberOfTerms()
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

        // A copy of all the terms for one vector of columns would take at least 16 MB.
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
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(19)]
    public void VectorProductsAgreeForEitherStorageOrder(int columns)
    {
        // Read one matrix by its adjacent rows, its transpose by adjacent columns, and a copy with padding
        // between all entries.
        const int Rows = 6;
        var pitch = columns + 1;
        var data = new double[Rows * pitch];
        Array.Fill(data, double.NaN);
        var spread = new double[3 * data.Length];
        Array.Fill(spread, double.NaN);
        double[] weights = [2, -1, 0, 3, 1, -2];
        var expected = new double[columns];
        for (var i = 0; i < Rows; i++)
        {
            for (var j = 0; j < columns; j++)
            {
                data[i * pitch + j] = spread[3 * (i * pitch + j)] = 2 * i * i - 3 * j;
                expected[j] += weights[i] * data[i * pitch + j];
            }
        }

        var matrix = new ReadOnlyTensorSpan<double>(data, [Rows, columns], [pitch, columns == 1 ? 0 : 1]);
        var transposed = new ReadOnlyTensorSpan<double>(data, [columns, Rows], [columns == 1 ? 0 : 1, pitch]);
        var padded = new ReadOnlyTensorSpan<double>(spread, [Rows, columns], [3 * pitch, columns == 1 ? 0 : 3]);
        foreach (var beta in new[] { 0.0, -2.0 })
        {
            var x = Enumerable.Range(0, columns + 1).Select(j => (double)j).ToArray();
            var y = x.ToArray();
            var z = x.ToArray();
            Matrix.MultiplyVector(matrix, weights, x, 3, beta, transpose: true);
            Matrix.MultiplyVector(transposed, weights, y, 3, beta);
            Matrix.MultiplyVector(padded, weights, z, 3, beta, transpose: true);
            for (var j = 0; j < columns; j++)
            {
                Assert.Equal(3 * expected[j] + beta * j, x[j]);
            }

            // The element after the result is unused.
            Assert.Equal(columns, x[columns]);
            Assert.Equal(x, y);
            Assert.Equal(x, z);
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
    public void OversizedDimensionsNameTheOperandBeforeWriting()
    {
        Assert.SkipUnless(nint.Size == 8, "A 32-bit process cannot describe a dimension this long.");

        nint length = int.MaxValue;
        length++;
        double[] data = [7];
        double[] output = [11];
        ReadOnlyTensorSpan<double> Wide() => new(data, [1, length], [0, 0]);
        ReadOnlyTensorSpan<double> Tall() => new(data, [length, 1], [0, 0]);
        TensorSpan<double> Result() => new(output, [1, 1]);

        Assert.Throws<NumericsArgumentException>("left", () => Matrix.Multiply(Wide(), Tall(), Result()));
        Assert.Throws<NumericsArgumentException>("right", () =>
            Matrix.Multiply(new ReadOnlyTensorSpan<double>(data, [1, 1]), Wide(), Result()));
        Assert.Throws<NumericsArgumentException>("matrix", () => Matrix.MultiplyVector(Wide(), data, output));
        Assert.Throws<NumericsArgumentException>("matrix", () => Matrix.Gram(Tall(), Result()));
        Assert.Equal(11, output[0]);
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
