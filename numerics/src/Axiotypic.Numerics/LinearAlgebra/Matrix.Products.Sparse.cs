// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics.LinearAlgebra;

public static partial class Matrix
{
    // An expression such as new(values, [2, 2]) converts to any type, and the compiler would choose a sparse matrix over
    // a tensor for it. The lower priority of these overloads leaves such calls to the dense products.
    //
    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them. The
    // priority already decides between a sparse matrix and a tensor, so these keep the defaults of the other products.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>Writes the product of a sparse matrix and a vector.</summary>
    /// <remarks>
    /// The output prefix must not overlap the vector. Any extra destination elements are untouched. An entry that the
    /// matrix does not store adds nothing, even if the vector has NaN or infinity there.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="matrix"/> is null.</exception>
    /// <exception cref="NumericsArgumentException">The lengths do not fit the matrix, or the output overlaps the
    /// vector.</exception>
    [OverloadResolutionPriority(-1)]
    public static void MultiplyVector<T>(SparseMatrix<T> matrix, ReadOnlySpan<T> vector, Span<T> destination)
        where T : struct, IFloatingPointIeee754<T>
        => MultiplyVector(matrix, vector, destination, T.One, T.Zero);

    /// <summary>Computes y = α op(A) x + β y for a sparse matrix, optionally transposing it.</summary>
    /// <remarks>
    /// The output prefix must not overlap the vector. Any extra destination elements are untouched.
    /// A zero α or an empty contraction skips the product. A zero β ignores previous output values.
    /// The sums use the element precision and are scaled after accumulation. An entry that the matrix does not store
    /// adds nothing, even if the vector has NaN or infinity there.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="matrix"/> is null.</exception>
    /// <exception cref="NumericsArgumentException">The lengths do not fit the matrix, or the output overlaps the
    /// vector.</exception>
    [OverloadResolutionPriority(-1)]
    public static void MultiplyVector<T>(SparseMatrix<T> matrix, ReadOnlySpan<T> vector, Span<T> destination, T alpha,
        T beta, bool transpose = false)
        where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(matrix);
        var (rows, inner) = transpose
            ? (matrix.ColumnCount, matrix.RowCount) : (matrix.RowCount, matrix.ColumnCount);
        if (vector.Length != inner)
        {
            throw new NumericsArgumentException("The input length must equal the inner dimension.", nameof(vector));
        }

        if (destination.Length < rows)
        {
            throw new NumericsArgumentException("The destination is too short.", nameof(destination));
        }

        destination = destination[..rows];
        if (vector.Overlaps(destination))
        {
            throw new NumericsArgumentException("The output must not overlap the vector.", nameof(destination));
        }

        if (inner == 0 || alpha == T.Zero)
        {
            foreach (ref var output in destination)
            {
                output = beta == T.Zero ? T.Zero : beta * output;
            }
        }
        else if (!transpose)
        {
            for (var i = 0; i < rows; i++)
            {
                WriteProduct(ref destination[i], Dot(matrix.RowColumns(i), matrix.RowValues(i), vector), alpha, beta);
            }
        }
        else if (beta == T.Zero)
        {
            AddRows(matrix, vector, destination, alpha, beta, destination);
        }
        else
        {
            using var scratch = new PooledBuffer<T>(rows);
            AddRows(matrix, vector, destination, alpha, beta, scratch.Values);
        }
    }

    // Each addition waits for the one before it in the same sum, so four sums take less time than one.
    private static T Dot<T>(ReadOnlySpan<int> columns, ReadOnlySpan<T> values, ReadOnlySpan<T> vector)
        where T : struct, IFloatingPointIeee754<T>
    {
        values = values[..columns.Length];
        var (first, second, third, fourth) = (T.Zero, T.Zero, T.Zero, T.Zero);
        var k = 0;
        for (; k <= columns.Length - 4; k += 4)
        {
            first = T.MultiplyAddEstimate(values[k], vector[columns[k]], first);
            second = T.MultiplyAddEstimate(values[k + 1], vector[columns[k + 1]], second);
            third = T.MultiplyAddEstimate(values[k + 2], vector[columns[k + 2]], third);
            fourth = T.MultiplyAddEstimate(values[k + 3], vector[columns[k + 3]], fourth);
        }

        for (; k < columns.Length; k++)
        {
            first = T.MultiplyAddEstimate(values[k], vector[columns[k]], first);
        }

        return first + second + (third + fourth);
    }

    // The entries of a column are spread over the storage, so add a multiple of each row in turn. Previous output stays
    // in place until it has been scaled.
    private static void AddRows<T>(SparseMatrix<T> matrix, ReadOnlySpan<T> vector, Span<T> destination, T alpha,
        T beta, Span<T> sums) where T : struct, IFloatingPointIeee754<T>
    {
        sums.Fill(T.Zero);
        for (var i = 0; i < vector.Length; i++)
        {
            var columns = matrix.RowColumns(i);
            var values = matrix.RowValues(i)[..columns.Length];
            for (var k = 0; k < columns.Length; k++)
            {
                ref var sum = ref sums[columns[k]];
                sum = T.MultiplyAddEstimate(values[k], vector[i], sum);
            }
        }

        for (var i = 0; i < destination.Length; i++)
        {
            WriteProduct(ref destination[i], sums[i], alpha, beta);
        }
    }

    /// <summary>Writes the product of a sparse matrix and a rank-two tensor.</summary>
    /// <remarks>
    /// The destination must have the exact result shape and must not overlap the right operand. An entry that the
    /// matrix does not store adds nothing, even if the right operand has NaN or infinity there.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="left"/> is null.</exception>
    /// <exception cref="NumericsArgumentException">The shapes do not agree or are too large, two elements of the
    /// destination share storage, or it overlaps the right operand.</exception>
    [OverloadResolutionPriority(-1)]
    public static void Multiply<T>(SparseMatrix<T> left, in ReadOnlyTensorSpan<T> right, in TensorSpan<T> destination)
        where T : struct, IFloatingPointIeee754<T>
        => Multiply(left, right, destination, T.One, T.Zero);

    /// <summary>Computes C = α op(A) B + β C for a sparse matrix A, optionally transposing it.</summary>
    /// <remarks>
    /// The destination must have the exact result shape and must not overlap the right operand. To transpose the right
    /// operand, pass a view of it with its lengths and strides exchanged.
    /// A zero α or an empty contraction skips the product. A zero β ignores previous output values.
    /// The sums use the element precision and are scaled after accumulation. An entry that the matrix does not store
    /// adds nothing, even if the right operand has NaN or infinity there.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="left"/> is null.</exception>
    /// <exception cref="NumericsArgumentException">The shapes do not agree or are too large, two elements of the
    /// destination share storage, or it overlaps the right operand.</exception>
    [OverloadResolutionPriority(-1)]
    public static void Multiply<T>(SparseMatrix<T> left, in ReadOnlyTensorSpan<T> right, in TensorSpan<T> destination,
        T alpha, T beta, bool transposeLeft = false)
        where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(left);
        var (rows, inner) = transposeLeft
            ? (left.ColumnCount, left.RowCount) : (left.RowCount, left.ColumnCount);
        var (other, columns) = SparseMatrix.Dimensions(right);
        if (inner != other)
        {
            throw new NumericsArgumentException("The inner dimensions must agree.", nameof(right));
        }

        MatrixOutput.Validate(destination, rows, columns);
        MatrixOutput.Disjoint(right, destination);
        if (rows == 0 || columns == 0)
        {
            return;
        }

        if (inner == 0 || alpha == T.Zero)
        {
            for (var i = 0; i < rows; i++)
            {
                for (var j = 0; j < columns; j++)
                {
                    destination[i, j] = beta == T.Zero ? T.Zero : beta * destination[i, j];
                }
            }
        }
        else if (transposeLeft)
        {
            MultiplyTransposed(left, right, destination, alpha, beta);
        }
        else
        {
            MultiplyRows(left, right, destination, alpha, beta);
        }
    }

#pragma warning restore RS0026

    // Each row of the result is a sum of multiples of rows of the right operand. Taking a block of columns at a time
    // limits the workspace to two rows of that block, however wide the operand is.
    private static void MultiplyRows<T>(SparseMatrix<T> left, in ReadOnlyTensorSpan<T> right,
        in TensorSpan<T> destination, T alpha, T beta) where T : struct, IFloatingPointIeee754<T>
    {
        // Finding a row through the view can take longer than multiplying it.
        var total = (int)destination.Lengths[1];
        var adjacent = TryGetStorage(right, false, out var storage, out var rowStride, out var columnStride)
            && (columnStride == 1 || total == 1);
        var limit = Math.Min(total, BlockLength);
        using var scratch = new PooledBuffer<T>(adjacent ? limit : 2 * limit);
        for (var start = 0; start < total;)
        {
            var width = Math.Min(limit, total - start);
            var sums = scratch.Values[..width];
            var block = Block(right, 1, start, width);
            for (var i = 0; i < left.RowCount; i++)
            {
                sums.Fill(T.Zero);
                var columns = left.RowColumns(i);
                var values = left.RowValues(i);
                for (var k = 0; k < columns.Length; k++)
                {
                    var row = adjacent
                        ? storage.Slice(columns[k] * rowStride + start, width)
                        : ReadVector(block, 1, columns[k], scratch.Values[limit..]);
                    AddMultiple(row, values[k], sums);
                }

                for (var j = 0; j < width; j++)
                {
                    WriteProduct(ref destination[i, start + j], sums[j], alpha, beta);
                }
            }

            start += width;
        }
    }

    // Each entry of the left operand can add to a different row of the result. Taking a few columns at a time limits the
    // workspace to that part of the result and one row.
    private static void MultiplyTransposed<T>(SparseMatrix<T> left, in ReadOnlyTensorSpan<T> right,
        in TensorSpan<T> destination, T alpha, T beta) where T : struct, IFloatingPointIeee754<T>
    {
        var height = left.ColumnCount;
        var columns = (int)destination.Lengths[1];
        var limit = Math.Min(columns, (int)Math.Clamp(Array.MaxLength / (height + 1L), 1, PanelWidth));
        using var scratch = new PooledBuffer<T>(checked((height + 1) * limit));
        for (var start = 0; start < columns;)
        {
            var width = Math.Min(limit, columns - start);
            var sums = scratch.Values[..(height * width)];
            sums.Fill(T.Zero);
            var panel = Block(right, 1, start, width);
            for (var i = 0; i < left.RowCount; i++)
            {
                var row = ReadVector(panel, 1, i, scratch.Values.Slice(height * limit, width));
                var rows = left.RowColumns(i);
                var values = left.RowValues(i);
                for (var k = 0; k < rows.Length; k++)
                {
                    AddMultiple(row, values[k], sums.Slice(rows[k] * width, width));
                }
            }

            for (var i = 0; i < height; i++)
            {
                for (var j = 0; j < width; j++)
                {
                    WriteProduct(ref destination[i, start + j], sums[i * width + j], alpha, beta);
                }
            }

            start += width;
        }
    }

    private static void AddMultiple<T>(ReadOnlySpan<T> row, T scale, Span<T> sums)
        where T : struct, IFloatingPointIeee754<T>
    {
        // With fewer than eight sums the call costs more than it saves.
        if (sums.Length >= 8)
        {
            TensorPrimitives.MultiplyAddEstimate(row, scale, sums, sums);
            return;
        }

        for (var j = 0; j < sums.Length; j++)
        {
            sums[j] = T.MultiplyAddEstimate(row[j], scale, sums[j]);
        }
    }
}
