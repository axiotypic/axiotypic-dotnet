// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics;

public sealed class SymmetricProductTests
{
    [Fact]
    public void GramComputesColumnOrRowInnerProducts()
    {
        var matrix = new ReadOnlyTensorSpan<double>([1, 2, 3, 4, 5, 6], [3, 2]);
        var columns = new double[4];
        Matrix.Gram(matrix, new TensorSpan<double>(columns, [2, 2]));
        Assert.Equal([35.0, 44, 44, 56], columns);

        var rows = new double[9];
        Matrix.Gram(matrix, new TensorSpan<double>(rows, [3, 3]), transpose: true);
        Assert.Equal([5.0, 11, 17, 11, 25, 39, 17, 39, 61], rows);
    }

    [Theory]
    [InlineData(Triangle.Lower, false)]
    [InlineData(Triangle.Upper, false)]
    [InlineData(Triangle.Lower, true)]
    [InlineData(Triangle.Upper, true)]
    public void UpdateReadsOnlyTheSelectedTriangleAndMirrorsIt(Triangle triangle, bool transpose)
    {
        // Both views reduce the same two contiguous vectors, with padding between them.
        float[] data = [1, 3, 5, float.NaN, 2, 4, 6];
        var matrix = transpose ? new ReadOnlyTensorSpan<float>(data, [2, 3], [4, 1])
            : new ReadOnlyTensorSpan<float>(data, [3, 2], [1, 4]);
        float[] result = [10, -1, float.NaN, -1, float.NaN, -1, 30];
        result[triangle == Triangle.Lower ? 2 : 4] = 20;
        var destination = new TensorSpan<float>(result, [2, 2], [2, 4]);
        Matrix.SymmetricRankK(matrix, destination, -2, 0.5f, triangle, transpose);
        Assert.Equal([-65f, -1, -78, -1, -78, -1, -97], result);
    }

    [Fact]
    public void BothStridesCanBeNonunitAndPaddingCanShareStorage()
    {
        // Only the even positions are inputs and only the odd ones are outputs.
        double[] data = [1, 10, 2, 20, 3, 30, 4, 40];
        var matrix = new ReadOnlyTensorSpan<double>(data, [2, 2], [4, 2]);
        var destination = new TensorSpan<double>(data.AsSpan(1), [2, 2], [4, 2]);
        Matrix.SymmetricRankK(matrix, destination, 1.0, -1.0, Triangle.Upper, transpose: true);
        Assert.Equal([1.0, -5, 2, -9, 3, -9, 4, -15], data);
    }

    [Fact]
    public void ZeroMultipliersIgnoreNonfiniteEntries()
    {
        var matrix = new ReadOnlyTensorSpan<double>([double.NaN, double.PositiveInfinity], [1, 2]);
        double[] result = [2, double.NaN, 3, 4];
        var destination = new TensorSpan<double>(result, [2, 2]);
        Matrix.SymmetricRankK(matrix, destination, -0.0, 2.0);
        Assert.Equal([4.0, 6, 6, 8], result);
        Array.Fill(result, double.NaN);
        Matrix.SymmetricRankK(matrix, destination, 0.0, 0.0);
        Assert.Equal([0.0, 0, 0, 0], result);
        Array.Fill(result, double.NaN);
        Matrix.Gram(new ReadOnlyTensorSpan<double>([2, 3], [1, 2]), destination);
        Assert.Equal([4.0, 6, 6, 9], result);
    }

    [Fact]
    public void NonfiniteProductsFollowIeeeArithmetic()
    {
        var result = new double[4];
        Matrix.Gram(new ReadOnlyTensorSpan<double>([double.PositiveInfinity, 0, 1, 2], [2, 2]),
            new TensorSpan<double>(result, [2, 2]));
        Assert.Equal(double.PositiveInfinity, result[0]);
        Assert.True(double.IsNaN(result[1]));
        Assert.True(double.IsNaN(result[2]));
        Assert.Equal(4, result[3]);
    }

    [Fact]
    public void EmptyReductionScalesTheChosenTriangleAndEmptyOutputNeedsNoStorage()
    {
        var matrix = new ReadOnlyTensorSpan<double>(Array.Empty<double>(), [0, 2]);
        double[] result = [1, 2, 3, 4];
        var destination = new TensorSpan<double>(result, [2, 2]);
        Matrix.SymmetricRankK(matrix, destination, double.PositiveInfinity, -2.0, Triangle.Upper);
        Assert.Equal([-2.0, -4, -4, -8], result);
        Matrix.Gram(matrix, destination);
        Assert.Equal([0.0, 0, 0, 0], result);
        Matrix.Gram(matrix, new TensorSpan<double>(Array.Empty<double>(), [0, 0]), transpose: true);
    }

    [Theory]
    [InlineData(7, 5)]
    [InlineData(1024, 5)]
    [InlineData(262145, 5)]
    [InlineData(524289, 2)]
    public void RepeatedRowsRespectBlockBoundariesAndApplyBetaOnce(int length, int order)
    {
        // Part of a block, a whole one, and many with a last block of one row.
        var matrix = new ReadOnlyTensorSpan<double>([1, 2, 3, 4, 5], [length, order], [0, 1]);
        var result = new double[order * order];
        Array.Fill(result, 3.0);
        Matrix.SymmetricRankK(matrix, new TensorSpan<double>(result, [order, order]), 2.0, -0.5);
        for (var i = 0; i < order; i++)
        {
            for (var j = 0; j < order; j++)
            {
                Assert.Equal(2.0 * length * (i + 1) * (j + 1) - 1.5, result[i * order + j]);
            }
        }
    }

    [Theory]
    [InlineData(Triangle.Lower, false)]
    [InlineData(Triangle.Upper, false)]
    [InlineData(Triangle.Lower, true)]
    [InlineData(Triangle.Upper, true)]
    public void ManyBlocksReadOnlyTheSelectedTriangle(Triangle triangle, bool transpose)
    {
        // Two whole blocks and part of a third, with more vectors than one tile holds. Small integers keep every
        // sum exact. The same storage serves as X or as its transpose.
        const int length = 2500;
        const int order = 35;
        var data = new double[length * order];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = (i * 7 + i / order * 5) % 37 - 18;
        }

        var matrix = transpose ? new ReadOnlyTensorSpan<double>(data, [order, length], [1, order])
            : new ReadOnlyTensorSpan<double>(data, [length, order]);
        var result = new double[order * (order + 1)];
        Array.Fill(result, double.NaN);
        var destination = new TensorSpan<double>(result, [order, order], [order + 1, 1]);
        for (var i = 0; i < order; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                (triangle == Triangle.Lower ? ref destination[i, j] : ref destination[j, i]) = 10 * i + j;
            }
        }

        Matrix.SymmetricRankK(matrix, destination, 2, -3, triangle, transpose);
        for (var i = 0; i < order; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                var sum = 0.0;
                for (var k = 0; k < length; k++)
                {
                    sum += data[k * order + i] * data[k * order + j];
                }

                Assert.Equal(2 * sum - 3 * (10 * i + j), destination[i, j]);
                Assert.Equal(destination[i, j], destination[j, i]);
            }

            Assert.True(double.IsNaN(result[i * (order + 1) + order]));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(31)]
    [InlineData(32)]
    [InlineData(33)]
    [InlineData(65)]
    public void AdjacentRowsGiveTheDotProductOfEachPairExactly(int order)
    {
        CheckAdjacentRows<double>(order);
        CheckAdjacentRows<float>(order);
        CheckAdjacentRows<Half>(order);
    }

    private static void CheckAdjacentRows<T>(int order) where T : struct, IFloatingPointIeee754<T>
    {
        const int length = 21;
        const int pitch = length + 2;
        var rng = new Pcg64Dxsm(5);
        var data = new T[order * pitch];
        Array.Fill(data, T.NaN);
        for (var i = 0; i < order; i++)
        {
            for (var k = 0; k < length; k++)
            {
                data[i * pitch + k] = T.CreateChecked(2 * rng.NextDouble() - 1);
            }
        }

        var matrix = new ReadOnlyTensorSpan<T>(data, [order, length], [order == 1 ? 0 : pitch, 1]);
        var alpha = T.CreateChecked(1.3);
        foreach (var beta in new[] { T.Zero, T.CreateChecked(-0.7) })
        {
            foreach (var triangle in new[] { Triangle.Lower, Triangle.Upper })
            {
                // The other triangle, and with a zero scale the selected one too, holds values to ignore.
                var result = new T[order * order];
                Array.Fill(result, T.NaN);
                for (var i = 0; i < order && beta != T.Zero; i++)
                {
                    for (var j = 0; j <= i; j++)
                    {
                        result[triangle == Triangle.Lower ? i * order + j : j * order + i] = T.CreateChecked(i - j);
                    }
                }

                Matrix.SymmetricRankK(matrix, new TensorSpan<T>(result, [order, order]), alpha, beta, triangle,
                    transpose: true);
                for (var i = 0; i < order; i++)
                {
                    for (var j = 0; j <= i; j++)
                    {
                        var expected = alpha * TensorPrimitives.Dot<T>(data.AsSpan(i * pitch, length),
                            data.AsSpan(j * pitch, length));
                        if (beta != T.Zero)
                        {
                            expected += beta * T.CreateChecked(i - j);
                        }

                        Assert.Equal(expected, result[i * order + j]);
                        Assert.Equal(expected, result[j * order + i]);
                    }
                }
            }
        }
    }

    [Fact]
    public void InvalidShapeOverlapAndTriangleAreRejectedBeforeWriting()
    {
        double[] data = [1, 2, 3, 4, 5, 6, 7];
        Assert.Throws<NumericsArgumentException>(() => Matrix.Gram(
            new ReadOnlyTensorSpan<double>([1, 2], [2]), new TensorSpan<double>(data, [2, 2])));
        Assert.Throws<NumericsArgumentException>(() => Matrix.Gram(
            new ReadOnlyTensorSpan<double>([1, 2], [1, 2]), new TensorSpan<double>(data, [1, 4])));
        Assert.Throws<NumericsArgumentException>(() => Matrix.Gram(
            new ReadOnlyTensorSpan<double>([1, 2], [1, 2]), new TensorSpan<double>(data, [2, 2], [0, 1])));
        Assert.Throws<NumericsArgumentException>(() => Matrix.SymmetricRankK(
            new ReadOnlyTensorSpan<double>(data, [2, 2]), new TensorSpan<double>(data.AsSpan(3), [2, 2]), 0.0, 0.0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Matrix.SymmetricRankK(
            new ReadOnlyTensorSpan<double>([1, 2], [1, 2]), new TensorSpan<double>(data, [2, 2]), 1.0, 0.0, (Triangle)2));
        Assert.Equal([1.0, 2, 3, 4, 5, 6, 7], data);
    }

    [Fact]
    public void LogDeterminantUsesTheOriginalMatrixAndOwnedFactor()
    {
        double[] values = [4, 2, 2, 10];
        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(values, [2, 2]));
        Array.Clear(values);
        factor.GetL().AsTensorSpan().Clear();
        Assert.Equal(Math.Log(36), factor.LogDeterminant(), 1e-14);
    }

    [Theory]
    [InlineData(1e300)]
    [InlineData(1e-300)]
    [InlineData(double.Epsilon)]
    [InlineData(double.MaxValue)]
    public void LogDeterminantDoesNotFormAnExtremeProduct(double diagonal)
    {
        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(
            [diagonal, 0, 0, 0, diagonal, 0, 0, 0, diagonal], [3, 3]));
        Assert.Equal(3 * Math.Log(diagonal), factor.LogDeterminant(), 1e-12);
    }

    [Fact]
    public void LogDeterminantResolvesNearlyReciprocalScales()
    {
        var perturbation = Math.BitIncrement(1.0);
        var large = Math.ScaleB(perturbation * perturbation, 1000);
        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(
            [large, 0, 0, Math.ScaleB(1, -1000)], [2, 2]));
        Assert.Equal(2 * Math.Log(perturbation), factor.LogDeterminant(), 1e-30);
    }

    [Fact]
    public void LogDeterminantRetainsSmallTermsBetweenLargeOppositeLogs()
    {
        var middle = Math.BitIncrement(1.0);
        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(
            [Math.ScaleB(1, 1000), 0, 0, 0, middle * middle, 0, 0, 0, Math.ScaleB(1, -1000)], [3, 3]));
        Assert.Equal(2 * Math.Log(middle), factor.LogDeterminant(), 1e-30);
    }
}
