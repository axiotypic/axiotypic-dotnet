// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics.LinearAlgebra;

public static partial class Matrix
{
    /// <summary>
    /// Writes the Gram matrix XᵀX of the columns of <paramref name="matrix"/>,
    /// or XXᵀ of its rows when <paramref name="transpose"/> is true.
    /// </summary>
    /// <remarks>The square destination must be disjoint from the input. Each pair is computed once and mirrored.</remarks>
    /// <exception cref="NumericsArgumentException">The shapes do not agree, a dimension exceeds
    /// <see cref="int.MaxValue"/>, or an output overlaps an input or another output.</exception>
    public static void Gram<T>(in ReadOnlyTensorSpan<T> matrix, in TensorSpan<T> destination, bool transpose = false)
        where T : struct, IFloatingPointIeee754<T> =>
        SymmetricRankK(matrix, destination, T.One, T.Zero, transpose: transpose);

    /// <summary>
    /// Updates C with α XᵀX + β C, or α XXᵀ + β C when <paramref name="transpose"/> is true.
    /// X is <paramref name="matrix"/> and C is <paramref name="destination"/>.
    /// </summary>
    /// <remarks>
    /// Only the selected triangle of C is read. Both triangles are written, with each
    /// off-diagonal entry copied to its mirror. The square destination must be disjoint
    /// from X. A zero multiplier skips reading the corresponding entries. A product
    /// with zero inner dimension contributes zero.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="triangle"/> is not a defined triangle.</exception>
    /// <exception cref="NumericsArgumentException">The shapes do not agree, a dimension exceeds
    /// <see cref="int.MaxValue"/>, or an output overlaps an input or another output.</exception>
    public static void SymmetricRankK<T>(in ReadOnlyTensorSpan<T> matrix, in TensorSpan<T> destination,
        T alpha, T beta, Triangle triangle = Triangle.Lower, bool transpose = false)
        where T : struct, IFloatingPointIeee754<T>
    {
        DenseMatrix.CheckTriangle(triangle);
        var (rows, columns) = Dimensions(matrix);
        var (order, length) = transpose ? (rows, columns) : (columns, rows);
        MatrixOutput.Validate(destination, order, order);
        MatrixOutput.Disjoint(matrix, destination);
        if (order == 0)
        {
            return;
        }

        if (length == 0 || alpha == T.Zero)
        {
            for (var i = 0; i < order; i++)
            {
                for (var j = 0; j <= i; j++)
                {
                    StoreSymmetric(destination, i, j, T.Zero, beta, triangle);
                }
            }

            return;
        }

        var dimension = transpose ? 1 : 0;
        if (length == 1 || matrix.Strides[dimension] == 1)
        {
            // Adjacent rows or columns can be read directly, even on padded views. Take a few of them at a time as the
            // right factor, so that they stay in cache.
            for (int first = 0, end; first < order; first = end)
            {
                end = PanelEnd(first, order);
                for (var i = first; i < order; i++)
                {
                    var left = ReadVector(matrix, dimension, i, []);
                    var last = Math.Min(i, end - 1);
                    for (var j = first; j <= last; j++)
                    {
                        var right = ReadVector(matrix, dimension, j, []);
                        StoreSymmetric(destination, i, j, alpha * PinnedPrimitives.Dot(left, right), beta, triangle);
                    }
                }
            }
        }
        else
        {
            PackedGram(matrix, destination, order, length, dimension, alpha, beta, triangle);
        }
    }

    // The number of entries of each vector to copy and multiply at a time.
    private const int BlockLength = 1024;

    private static ReadOnlyTensorSpan<T> Block<T>(in ReadOnlyTensorSpan<T> matrix, int dimension, int start,
        int length)
        => length == matrix.Lengths[dimension] ? matrix
            : dimension == 0 ? matrix[start..(start + length), ..] : matrix[.., start..(start + length)];

    private static ReadOnlySpan<T> ReadVector<T>(scoped in ReadOnlyTensorSpan<T> matrix,
        int dimension, int index, Span<T> scratch)
    {
        Span<nint> coordinates = [0, 0];
        coordinates[1 - dimension] = index;
        return TensorViews.ReadLane(matrix, coordinates, dimension, scratch);
    }

    private static void CopyVector<T>(in ReadOnlyTensorSpan<T> matrix, int dimension, int index, Span<T> destination)
    {
        // Adjacent entries, or a single one, come back as a view of the matrix.
        var vector = ReadVector(matrix, dimension, index, destination);
        if (vector != destination)
        {
            vector.CopyTo(destination);
        }
    }

    // Accumulate the products over blocks of each vector's entries, first copied to adjacent storage, and over
    // a few vectors at a time so that they stay in cache. Store off-diagonal partial sums in the unselected triangle
    // of C because its old values are unused. This limits the workspace to BlockLength + 1 entries per row of C,
    // about a million entries up to order 1,024 and no more than C itself beyond that.
    private static void PackedGram<T>(in ReadOnlyTensorSpan<T> matrix, in TensorSpan<T> destination,
        int order, int length, int dimension, T alpha, T beta, Triangle triangle)
        where T : struct, IFloatingPointIeee754<T>
    {
        var width = Math.Min(length, BlockLength);
        using var scratch = new PooledBuffer<T>(checked(order * (width + 1)));
        var buffer = scratch.Values;
        var diagonal = buffer.Slice(order * width, order);
        for (var start = 0; start < length;)
        {
            var end = start + Math.Min(width, length - start);
            var block = Block(matrix, dimension, start, end - start);
            for (var i = 0; i < order; i++)
            {
                CopyVector(block, dimension, i, buffer.Slice(i * width, end - start));
            }

            for (int first = 0, panelEnd; first < order; first = panelEnd)
            {
                panelEnd = PanelEnd(first, order);
                for (var i = first; i < order; i++)
                {
                    var left = buffer.Slice(i * width, end - start);
                    var last = Math.Min(i, panelEnd - 1);
                    for (var j = first; j <= last; j++)
                    {
                        var sum = PinnedPrimitives.Dot<T>(left, buffer.Slice(j * width, end - start));
                        if (start > 0)
                        {
                            sum += PartialSum(destination, diagonal, i, j, triangle);
                        }

                        if (end < length)
                        {
                            PartialSum(destination, diagonal, i, j, triangle) = sum;
                        }
                        else
                        {
                            StoreSymmetric(destination, i, j, alpha * sum, beta, triangle);
                        }
                    }
                }
            }

            start = end;
        }
    }

    private static ref T PartialSum<T>(in TensorSpan<T> destination, Span<T> diagonal, int i, int j,
        Triangle triangle) =>
        ref i == j ? ref diagonal[i] : ref triangle == Triangle.Lower ? ref destination[j, i] : ref destination[i, j];

    private static void StoreSymmetric<T>(in TensorSpan<T> destination, int i, int j, T product, T beta,
        Triangle triangle) where T : struct, IFloatingPointIeee754<T>
    {
        var value = product;
        if (beta != T.Zero)
        {
            value += beta * (triangle == Triangle.Lower ? destination[i, j] : destination[j, i]);
        }

        destination[i, j] = value;
        if (i != j)
        {
            destination[j, i] = value;
        }
    }
}
