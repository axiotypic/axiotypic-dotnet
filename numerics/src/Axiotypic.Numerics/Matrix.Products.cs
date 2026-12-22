// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;

namespace Axiotypic.Numerics;

public static partial class Matrix
{
    /// <summary>Writes the matrix product of two rank-two tensors.</summary>
    /// <remarks>The destination must have the exact result shape and must not overlap either input.</remarks>
    public static void Multiply<T>(in ReadOnlyTensorSpan<T> left, in ReadOnlyTensorSpan<T> right,
        in TensorSpan<T> destination)
        where T : struct, IFloatingPointIeee754<T>
        => Multiply(left, right, destination, T.One, T.Zero);

    /// <summary>Computes C = α op(A) op(B) + β C, with optional transposition of each input.</summary>
    /// <remarks>
    /// The destination must have the exact result shape and must not overlap either input.
    /// A zero α or an empty contraction skips the product. A zero β ignores previous output values.
    /// The dot products use the element precision and are scaled after accumulation.
    /// </remarks>
    public static void Multiply<T>(in ReadOnlyTensorSpan<T> left, in ReadOnlyTensorSpan<T> right,
        in TensorSpan<T> destination, T alpha, T beta, bool transposeLeft = false, bool transposeRight = false)
        where T : struct, IFloatingPointIeee754<T>
    {
        var (rows, inner) = TensorViews.Dimensions(left);
        var (other, columns) = TensorViews.Dimensions(right);
        if (transposeLeft)
        {
            (rows, inner) = (inner, rows);
        }

        if (transposeRight)
        {
            (other, columns) = (columns, other);
        }

        if (inner != other)
        {
            throw new NumericsArgumentException("The inner dimensions must agree.", nameof(right));
        }

        MatrixOutput.Validate(destination, rows, columns);
        MatrixOutput.Disjoint(left, destination);
        MatrixOutput.Disjoint(right, destination);
        if (rows == 0 || columns == 0)
        {
            return;
        }

        if (alpha == T.Zero || inner == 0)
        {
            for (var i = 0; i < rows; i++)
            {
                for (var j = 0; j < columns; j++)
                {
                    destination[i, j] = beta == T.Zero ? T.Zero : beta * destination[i, j];
                }
            }

            return;
        }

        // For a right transpose the dot products can consume contiguous rows directly.
        if (!transposeLeft && transposeRight && left.Strides[1] == 1 && right.Strides[1] == 1)
        {
            for (var i = 0; i < rows; i++)
            {
                var row = left.GetSpan([i, 0], inner);
                for (var j = 0; j < columns; j++)
                {
                    var sum = TensorPrimitives.Dot(row, right.GetSpan([j, 0], inner));
                    WriteProduct(ref destination[i, j], sum, alpha, beta);
                }
            }

            return;
        }

        if (right.Strides[transposeRight ? 0 : 1] == 1 && destination.Strides[1] == 1 &&
            Vector.IsHardwareAccelerated && Vector<T>.IsSupported && columns >= Vector<T>.Count &&
            TryGetStorage(left, transposeLeft, out var a, out var leftStride, out var step) &&
            TryGetStorage(right, transposeRight, out var b, out var rightStride, out _))
        {
            MultiplyDense(a, b, destination, rows, columns, inner, alpha, beta, leftStride, step, rightStride);
            return;
        }

        // Portable path for narrow products and noncontiguous rows.
        for (var i = 0; i < rows; i++)
        {
            for (var j = 0; j < columns; j++)
            {
                var sum = T.Zero;
                for (var k = 0; k < inner; k++)
                {
                    var x = transposeLeft ? left[k, i] : left[i, k];
                    var y = transposeRight ? right[j, k] : right[k, j];
                    sum += x * y;
                }

                WriteProduct(ref destination[i, j], sum, alpha, beta);
            }
        }
    }

    /// <summary>Writes the product of a matrix and a vector.</summary>
    /// <remarks>The output prefix must not overlap either input. Any extra destination elements are untouched.</remarks>
    public static void MultiplyVector<T>(in ReadOnlyTensorSpan<T> matrix, ReadOnlySpan<T> vector,
        Span<T> destination)
        where T : struct, IFloatingPointIeee754<T>
        => MultiplyVector(matrix, vector, destination, T.One, T.Zero);

    /// <summary>Computes y = α op(A) x + β y, optionally transposing the matrix.</summary>
    /// <remarks>
    /// The output prefix must not overlap either input. Any extra destination elements are untouched.
    /// A zero α or an empty contraction skips the product. A zero β ignores previous output values.
    /// The dot products use the element precision and are scaled after accumulation.
    /// </remarks>
    public static void MultiplyVector<T>(in ReadOnlyTensorSpan<T> matrix, ReadOnlySpan<T> vector,
        Span<T> destination, T alpha, T beta, bool transpose = false)
        where T : struct, IFloatingPointIeee754<T>
    {
        var (rows, inner) = TensorViews.Dimensions(matrix);
        if (transpose)
        {
            (rows, inner) = (inner, rows);
        }

        if (vector.Length != inner)
        {
            throw new NumericsArgumentException("The input length must equal the inner dimension.", nameof(vector));
        }

        if (destination.Length < rows)
        {
            throw new NumericsArgumentException("The destination is too short.", nameof(destination));
        }

        destination = destination[..rows];
        MatrixOutput.Disjoint(matrix, destination);
        if (vector.Overlaps(destination))
        {
            throw new NumericsArgumentException("The output must not overlap the vector.", nameof(destination));
        }

        if (alpha == T.Zero || inner == 0)
        {
            for (var i = 0; i < rows; i++)
            {
                destination[i] = beta == T.Zero ? T.Zero : beta * destination[i];
            }

            return;
        }

        for (var i = 0; i < rows; i++)
        {
            var sum = T.Zero;
            if (!transpose && matrix.Strides[1] == 1)
            {
                sum = TensorPrimitives.Dot(matrix.GetSpan([i, 0], inner), vector);
            }
            else
            {
                for (var k = 0; k < inner; k++)
                {
                    sum += (transpose ? matrix[k, i] : matrix[i, k]) * vector[k];
                }
            }

            WriteProduct(ref destination[i], sum, alpha, beta);
        }
    }

    private static void WriteProduct<T>(ref T output, T sum, T alpha, T beta) where T : struct, IFloatingPointIeee754<T>
        => output = beta == T.Zero ? alpha * sum : alpha * sum + beta * output;

    private static bool TryGetStorage<T>(in ReadOnlyTensorSpan<T> matrix, bool transpose,
        out ReadOnlySpan<T> values, out int rowStride, out int columnStride)
    {
        values = default;
        rowStride = columnStride = 0;
        var r = matrix.Strides[0];
        var c = matrix.Strides[1];
        if (r < 0 || r > int.MaxValue || c < 0 || c > int.MaxValue)
        {
            return false;
        }

        // Each length was checked to fit an int. Both inputs are nonempty.
        var length = (long)(matrix.Lengths[0] - 1) * r + (long)(matrix.Lengths[1] - 1) * c + 1;
        if (length > int.MaxValue)
        {
            return false;
        }

        // SAFETY: the nonnegative strides place every element between [0, 0]
        // and the last logical corner. Only logical entries are used in the tile.
        unsafe
        {
            values = MemoryMarshal.CreateReadOnlySpan(in matrix[0, 0], (int)length);
        }

        rowStride = (int)(transpose ? c : r);
        columnStride = (int)(transpose ? r : c);
        return true;
    }
}
