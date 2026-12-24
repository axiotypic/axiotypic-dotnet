// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public sealed partial class CholeskyFactorization
{
    // The number of columns to factor at a time. It fills whole tiles of the matrix product for vectors of 128, 256 and
    // 512 bits. From three blocks up, this is faster than factoring by rows, unless the processor has no vectors.
    private const int BlockWidth = 24;
    private const int MinBlockedOrder = 3 * BlockWidth;

    // The number of rows below the diagonal block to solve at a time, so that they stay in the first level of cache.
    private const int SolveWidth = 64;

    // The smallest diagonal entry to factor in blocks. A block subtracts a sum of products, and a product below the
    // range of double rounds before the subtraction. From here up, that adds less than the rounding error of the
    // diagonal entries at any order. Below, it can change the sign of a pivot, so the factorization by rows takes over.
    private const double MinBlockedDiagonal = 1e-302;

    // Reads both triangles of a symmetric matrix and writes L and its mirror image over them.
    private static void FactorInBlocks(double[] matrix, int order)
    {
        // The first block also takes the columns left over, so that the others all have the same width.
        var width = BlockWidth + order % BlockWidth;
        using var scratch = new PooledBuffer<double>(width * SolveWidth);
        for (var start = 0; start < order;)
        {
            if (start > 0)
            {
                // Subtract the products of all the columns before this block at once. The mirror image holds the
                // right operand by rows, as the product needs it.
                var rows = order - start;
                Matrix.MultiplyDisjoint(
                    new ReadOnlyTensorSpan<double>(matrix.AsSpan(start * order), [rows, start], [order, 1]),
                    new ReadOnlyTensorSpan<double>(matrix.AsSpan(start), [start, width], [order, 1]),
                    new TensorSpan<double>(matrix.AsSpan(start * order + start), [rows, width], [order, 1]),
                    rows, width, start, -1.0, 1.0);
            }

            FactorRows(matrix, order, start, width, checkSymmetry: false);
            for (var first = start + width; first < order; first += SolveWidth)
            {
                SolveRows(matrix, order, start, width, first, Math.Min(SolveWidth, order - first), scratch.Values);
            }

            start += width;
            width = BlockWidth;
        }
    }

    // Solves X Lᵀ = B for a few rows below the diagonal block L. The scratch space holds the transpose of X, so that
    // each step works on all the rows at once. That is also the mirror image to store above the diagonal.
    private static void SolveRows(double[] matrix, int order, int start, int width, int first, int rows,
        Span<double> scratch)
    {
        for (var i = 0; i < rows; i++)
        {
            var row = matrix.AsSpan((first + i) * order + start, width);
            for (var k = 0; k < row.Length; k++)
            {
                scratch[k * rows + i] = row[k];
            }
        }

        for (var k = 0; k < width; k++)
        {
            var entries = scratch.Slice(k * rows, rows);
            var lower = matrix.AsSpan((start + k) * order + start, k + 1);
            for (var j = 0; j < k; j++)
            {
                TensorPrimitives.MultiplyAddEstimate(scratch.Slice(j * rows, rows), -lower[j], entries, entries);
            }

            // An entry that is not finite makes the diagonal entry of its row fail the test for a positive pivot.
            TensorPrimitives.Divide(entries, lower[k], entries);
            entries.CopyTo(matrix.AsSpan((start + k) * order + first));
        }

        for (var i = 0; i < rows; i++)
        {
            var row = matrix.AsSpan((first + i) * order + start, width);
            for (var k = 0; k < row.Length; k++)
            {
                row[k] = scratch[k * rows + i];
            }
        }
    }

    private static bool HasTinyDiagonal(ReadOnlySpan<double> matrix, int order)
    {
        for (var i = 0; i < order; i++)
        {
            if (matrix[i * (order + 1)] < MinBlockedDiagonal)
            {
                return true;
            }
        }

        return false;
    }

    // Compares the triangles a tile at a time, because a column has each entry in another cache line.
    private static bool IsSymmetric(ReadOnlySpan<double> matrix, int order,
        CancellationToken cancellationToken = default)
    {
        const int TileWidth = 32;
        for (var top = 0; top < order; top += TileWidth)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bottom = Math.Min(order, top + TileWidth);
            for (var left = 0; left <= top; left += TileWidth)
            {
                for (var i = top; i < bottom; i++)
                {
                    for (var j = left; j < Math.Min(i, left + TileWidth); j++)
                    {
                        if (matrix[i * order + j] != matrix[j * order + i])
                        {
                            return false;
                        }
                    }
                }
            }
        }

        return true;
    }
}
