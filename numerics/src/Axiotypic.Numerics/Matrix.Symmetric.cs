// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

public static partial class Matrix
{
    /// <summary>
    /// Writes the Gram matrix XᵀX of the columns of <paramref name="matrix"/>,
    /// or XXᵀ of its rows when <paramref name="transpose"/> is true.
    /// </summary>
    /// <remarks>The square destination must be disjoint from the input. Each pair is computed once and mirrored.</remarks>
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
    public static void SymmetricRankK<T>(in ReadOnlyTensorSpan<T> matrix, in TensorSpan<T> destination,
        T alpha, T beta, Triangle triangle = Triangle.Lower, bool transpose = false)
        where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)triangle, (uint)Triangle.Upper, nameof(triangle));
        var (rows, columns) = TensorViews.Dimensions(matrix);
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
            // Adjacent rows or columns can be read directly, even on padded views.
            for (var i = 0; i < order; i++)
            {
                var left = GramVector(matrix, dimension, i, []);
                for (var j = 0; j <= i; j++)
                {
                    var right = GramVector(matrix, dimension, j, []);
                    StoreSymmetric(destination, i, j, alpha * TensorPrimitives.Dot(left, right), beta, triangle);
                }
            }
        }
        else
        {
            PackedGram(matrix, destination, order, length, dimension, alpha, beta, triangle);
        }
    }

    private static ReadOnlySpan<T> GramVector<T>(scoped in ReadOnlyTensorSpan<T> matrix,
        int dimension, int index, Span<T> scratch)
    {
        Span<nint> coordinates = [0, 0];
        coordinates[1 - dimension] = index;
        return TensorViews.ReadLane(matrix, coordinates, dimension, scratch);
    }

    // Pack a panel of vectors for reuse, reserving a spare vector for products
    // outside that panel. A typical strided input is gathered just once.
    private static void PackedGram<T>(in ReadOnlyTensorSpan<T> matrix, in TensorSpan<T> destination,
        int order, int length, int dimension, T alpha, T beta, Triangle triangle)
        where T : struct, IFloatingPointIeee754<T>
    {
        var capacity = Math.Min(order, MatrixLanes<T>.MaxCopiedElements / length);
        if (capacity < Math.Min(order, 2))
        {
            // Even a single pair exceeds the packing budget.
            for (var i = 0; i < order; i++)
            {
                for (var j = 0; j <= i; j++)
                {
                    var sum = T.Zero;
                    for (var k = 0; k < length; k++)
                    {
                        sum += dimension == 0 ? matrix[k, i] * matrix[k, j] : matrix[i, k] * matrix[j, k];
                    }

                    StoreSymmetric(destination, i, j, alpha * sum, beta, triangle);
                }
            }

            return;
        }

        var width = capacity == order ? capacity : capacity - 1;
        var buffer = ArrayPool<T>.Shared.Rent(capacity * length);
        try
        {
            for (var start = 0; start < order;)
            {
                var end = start + Math.Min(width, order - start);
                for (var j = start; j < end; j++)
                {
                    GramVector(matrix, dimension, j, buffer.AsSpan((j - start) * length, length));
                }

                for (var i = start; i < order; i++)
                {
                    ReadOnlySpan<T> left = i < end
                        ? buffer.AsSpan((i - start) * length, length)
                        : GramVector(matrix, dimension, i, buffer.AsSpan(width * length, length));
                    var last = Math.Min(i, end - 1);
                    for (var j = start; j <= last; j++)
                    {
                        var right = buffer.AsSpan((j - start) * length, length);
                        StoreSymmetric(destination, i, j, alpha * TensorPrimitives.Dot(left, right), beta, triangle);
                    }
                }

                start = end;
            }
        }
        finally
        {
            ArrayPool<T>.Shared.Return(buffer, RuntimeHelpers.IsReferenceOrContainsReferences<T>());
        }
    }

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
