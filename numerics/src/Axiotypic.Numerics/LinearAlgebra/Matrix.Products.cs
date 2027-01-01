// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Axiotypic.Numerics.LinearAlgebra;

public static partial class Matrix
{
    /// <summary>Writes the matrix product of two rank-two tensors.</summary>
    /// <remarks>
    /// The destination must have the exact result shape and must not overlap either input. To multiply elements in the
    /// same position instead, use <see cref="MultiplyElementwise"/>.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The shapes do not agree, a dimension exceeds
    /// <see cref="int.MaxValue"/>, or an output overlaps an input or another output.</exception>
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
    /// <exception cref="NumericsArgumentException">The shapes do not agree, a dimension exceeds
    /// <see cref="int.MaxValue"/>, or an output overlaps an input or another output.</exception>
#pragma warning disable RS0026 // The other overload with options takes a sparse matrix.
    public static void Multiply<T>(in ReadOnlyTensorSpan<T> left, in ReadOnlyTensorSpan<T> right,
        in TensorSpan<T> destination, T alpha, T beta, bool transposeLeft = false, bool transposeRight = false)
#pragma warning restore RS0026
        where T : struct, IFloatingPointIeee754<T>
    {
        var (rows, inner) = Dimensions(left);
        var (other, columns) = Dimensions(right);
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
        MultiplyDisjoint(left, right, destination, rows, columns, inner, alpha, beta, transposeLeft, transposeRight);
    }

    // The caller must know that the shapes agree and that the destination shares no element with an input. The check
    // above takes a step for each element of blocks that interleave, such as two blocks of columns of one matrix.
    internal static void MultiplyDisjoint<T>(in ReadOnlyTensorSpan<T> left, in ReadOnlyTensorSpan<T> right,
        in TensorSpan<T> destination, int rows, int columns, int inner, T alpha, T beta, bool transposeLeft = false,
        bool transposeRight = false)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (rows == 0 || columns == 0)
        {
            return;
        }

        if (alpha == T.Zero || inner == 0)
        {
            ScaleOutput(destination, beta);
            return;
        }

        // For a right transpose the dot products can consume contiguous rows directly. Multiply every row of the left
        // operand by a few rows of the right one at a time, so that those stay in cache.
        if (!transposeLeft && transposeRight && left.Strides[1] == 1 && right.Strides[1] == 1)
        {
            for (int first = 0, end; first < columns; first = end)
            {
                end = PanelEnd(first, columns);
                for (var i = 0; i < rows; i++)
                {
                    var row = left.GetSpan([i, 0], inner);
                    for (var j = first; j < end; j++)
                    {
                        var sum = PinnedPrimitives.Dot(row, right.GetSpan([j, 0], inner));
                        WriteProduct(ref destination[i, j], sum, alpha, beta);
                    }
                }
            }

            return;
        }

        var stored = TryGetStorage(left, transposeLeft, out var a, out var leftStride, out var leftStep) &
            TryGetStorage(right, transposeRight, out var b, out var rightStride, out var rightStep);
        var covered = 0;
        if (stored && rightStep == 1 && destination.Strides[1] == 1 &&
            Vector.IsHardwareAccelerated && Vector<T>.IsSupported && columns >= Vector<T>.Count)
        {
            covered = MultiplyDense(a, b, destination, rows, columns, inner, alpha, beta, leftStride, leftStep,
                rightStride);
            if (covered == columns)
            {
                return;
            }
        }

        // Copying costs more than it saves for the smallest products.
        if (stored && FewerProductsThan(rows, inner, columns - covered, 32))
        {
            MultiplySmall(a, b, destination, rows, covered, inner, alpha, beta, leftStride, leftStep, rightStride,
                rightStep);
            return;
        }

        while (covered < columns)
        {
            var end = PanelEnd(covered, columns);
            MultiplyColumns(left, right, destination, covered, end - covered, alpha, beta,
                transposeLeft ? 0 : 1, transposeRight ? 1 : 0);
            covered = end;
        }
    }

    // The number of columns or vectors to multiply at a time, so that they stay in cache.
    private const int PanelWidth = 32;

    // A final partial panel can end at int.MaxValue. Clip the step before adding it.
    private static int PanelEnd(int start, int length) => start + Math.Min(PanelWidth, length - start);

    // Repeated inputs and a large native destination can require more products than fit in a long.
    private static bool FewerProductsThan(int rows, int inner, int columns, int limit)
    {
        var terms = (long)rows * inner;
        return terms < limit && terms * columns < limit;
    }

    private static void MultiplySmall<T>(ReadOnlySpan<T> left, ReadOnlySpan<T> right, in TensorSpan<T> destination,
        int rows, int first, int inner, T alpha, T beta, int leftStride, int leftStep, int rightStride, int rightStep)
        where T : struct, IFloatingPointIeee754<T>
    {
        for (var i = 0; i < rows; i++)
        {
            for (var j = first; j < destination.Lengths[1]; j++)
            {
                var sum = T.Zero;
                for (var k = 0; k < inner; k++)
                {
                    sum += left[i * leftStride + k * leftStep] * right[k * rightStride + j * rightStep];
                }

                WriteProduct(ref destination[i, j], sum, alpha, beta);
            }
        }
    }

    // Writes a few columns that the dense kernel leaves: too few to fill a vector, or not adjacent in memory. Both
    // operands are copied to adjacent storage a block at a time, so that each entry is a sum of vectorized dot
    // products. The workspace is at most BlockLength entries of each column and of one row. Only a longer inner
    // dimension also needs partial sums, one for each result: less than 1/32 of the entries of the left operand.
    // The dimensions are those to sum over.
    private static void MultiplyColumns<T>(in ReadOnlyTensorSpan<T> left, in ReadOnlyTensorSpan<T> right,
        in TensorSpan<T> destination, int first, int width, T alpha, T beta, int leftDimension, int rightDimension)
        where T : struct, IFloatingPointIeee754<T>
    {
        var rows = (int)destination.Lengths[0];
        var inner = (int)left.Lengths[leftDimension];
        var stride = Math.Min(inner, BlockLength);
        var copied = (width + 1) * stride;
        using var scratch = new PooledBuffer<T>(inner == stride ? copied : checked(copied + rows * width));
        var buffer = scratch.Values;
        var stored = TensorViews.TryGetStorageRange(destination.Strides[1..], width, out var step, out var size);
        for (var start = 0; start < inner;)
        {
            var end = start + Math.Min(stride, inner - start);
            var block = Block(right, rightDimension, start, end - start);
            for (var j = 0; j < width; j++)
            {
                CopyVector(block, rightDimension, first + j, buffer.Slice(j * stride, end - start));
            }

            block = Block(left, leftDimension, start, end - start);
            for (var i = 0; i < rows; i++)
            {
                var row = ReadVector(block, leftDimension, i, buffer.Slice(width * stride, end - start));
                Span<T> output = default;
                if (end == inner && stored)
                {
                    // SAFETY: the range ends at the last column of this panel. Only logical elements
                    // at multiples of the column stride are written, even on a padded or transposed view.
                    unsafe
                    {
                        output = MemoryMarshal.CreateSpan(ref destination[i, first], size);
                    }
                }

                for (var j = 0; j < width; j++)
                {
                    var sum = PinnedPrimitives.Dot(row, buffer.Slice(j * stride, end - start));
                    if (start > 0)
                    {
                        sum += buffer[copied + i * width + j];
                    }

                    if (end < inner)
                    {
                        buffer[copied + i * width + j] = sum;
                    }
                    else if (!output.IsEmpty)
                    {
                        WriteProduct(ref output[j * step], sum, alpha, beta);
                    }
                    else
                    {
                        WriteProduct(ref destination[i, first + j], sum, alpha, beta);
                    }
                }
            }

            start = end;
        }
    }

    /// <summary>Writes the product of a matrix and a vector.</summary>
    /// <remarks>The output prefix must not overlap either input. Any extra destination elements are untouched.</remarks>
    /// <exception cref="NumericsArgumentException">The matrix is not rank two, a dimension exceeds
    /// <see cref="int.MaxValue"/>, the lengths do not fit, or the output overlaps an input.</exception>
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
    /// <exception cref="NumericsArgumentException">The matrix is not rank two, a dimension exceeds
    /// <see cref="int.MaxValue"/>, the lengths do not fit, or the output overlaps an input.</exception>
#pragma warning disable RS0026 // The other overload with options takes a sparse matrix.
    public static void MultiplyVector<T>(in ReadOnlyTensorSpan<T> matrix, ReadOnlySpan<T> vector,
        Span<T> destination, T alpha, T beta, bool transpose = false)
#pragma warning restore RS0026
        where T : struct, IFloatingPointIeee754<T>
    {
        var (rows, inner) = Dimensions(matrix);
        if (transpose)
        {
            (rows, inner) = (inner, rows);
        }

        destination = VectorOutput(rows, inner, vector, destination);
        MatrixOutput.Disjoint(matrix, destination);
        if (alpha == T.Zero || rows == 0 || inner == 0)
        {
            ScaleOutput(destination, beta);
            return;
        }

        var dimension = transpose ? 0 : 1;
        var adjacent = matrix.Strides[dimension] == 1;
        if (!adjacent && TryGetStorage(matrix, transpose, out var values, out var rowStride, out var columnStride))
        {
            // With fewer than eight results the calls cost more than they save.
            if (rows >= 8 && rowStride == 1)
            {
                if (beta == T.Zero)
                {
                    AddMultiples(values, columnStride, vector, destination, alpha, beta, destination);
                }
                else
                {
                    using var scratch = new PooledBuffer<T>(rows);
                    AddMultiples(values, columnStride, vector, destination, alpha, beta, scratch.Values);
                }

                return;
            }

            for (var i = 0; i < rows; i++)
            {
                WriteProduct(ref destination[i], Dot(values[(i * rowStride)..], columnStride, vector), alpha, beta);
            }

            return;
        }

        for (var i = 0; i < rows; i++)
        {
            var sum = T.Zero;
            if (adjacent)
            {
                sum = PinnedPrimitives.Dot(ReadVector(matrix, dimension, i, []), vector);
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

    // Only the prefix that receives the product needs to be disjoint.
    private static Span<T> VectorOutput<T>(int rows, int inner, ReadOnlySpan<T> vector, Span<T> destination)
    {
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

        return destination;
    }

    private static void ScaleOutput<T>(Span<T> destination, T beta) where T : struct, IFloatingPointIeee754<T>
    {
        for (var i = 0; i < destination.Length; i++)
        {
            destination[i] = beta == T.Zero ? T.Zero : beta * destination[i];
        }
    }

    private static void ScaleOutput<T>(in TensorSpan<T> destination, T beta) where T : struct, IFloatingPointIeee754<T>
    {
        for (var i = 0; i < destination.Lengths[0]; i++)
        {
            for (var j = 0; j < destination.Lengths[1]; j++)
            {
                ref var output = ref destination[i, j];
                output = beta == T.Zero ? T.Zero : beta * output;
            }
        }
    }

    private static T Dot<T>(ReadOnlySpan<T> values, int stride, ReadOnlySpan<T> vector)
        where T : struct, IFloatingPointIeee754<T>
    {
        var sum = T.Zero;
        for (var k = 0; k < vector.Length; k++)
        {
            sum += values[k * stride] * vector[k];
        }

        return sum;
    }

    // Adds a multiple of each of the adjacent vectors in turn, rather than read across them for each dot product.
    // Every sum has the same terms in the same order. Previous output stays in place until it has been scaled.
    private static void AddMultiples<T>(ReadOnlySpan<T> values, int step, ReadOnlySpan<T> vector,
        Span<T> destination, T alpha, T beta, Span<T> sums) where T : struct, IFloatingPointIeee754<T>
    {
        var length = destination.Length;
        sums.Fill(T.Zero);
        for (var k = 0; k < vector.Length; k++)
        {
            PinnedPrimitives.MultiplyAdd(values.Slice(k * step, length), vector[k], sums, sums);
        }

        for (var i = 0; i < length; i++)
        {
            WriteProduct(ref destination[i], sums[i], alpha, beta);
        }
    }

    private static void WriteProduct<T>(ref T output, T sum, T alpha, T beta) where T : struct, IFloatingPointIeee754<T>
        => output = beta == T.Zero ? alpha * sum : alpha * sum + beta * output;

    // A broadcast or empty tensor can have a dimension too long for our indices. Name the caller's argument
    // instead of letting the conversion to int throw an OverflowException.
    internal static (int Rows, int Columns) Dimensions<T>(in ReadOnlyTensorSpan<T> matrix,
        [CallerArgumentExpression(nameof(matrix))] string? name = null)
    {
        if (matrix.Rank == 2 && (matrix.Lengths[0] > int.MaxValue || matrix.Lengths[1] > int.MaxValue))
        {
            throw new NumericsArgumentException("The matrix has too many rows or columns.", name);
        }

        return TensorViews.Dimensions(matrix, name);
    }

    // Requires a nonempty rank-two view whose dimensions fit in an int.
    internal static bool TryGetStorage<T>(in ReadOnlyTensorSpan<T> matrix, bool transpose,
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

        var length = (long)(matrix.Lengths[0] - 1) * r + (long)(matrix.Lengths[1] - 1) * c + 1;
        if (length > int.MaxValue)
        {
            return false;
        }

        // SAFETY: the nonnegative strides place every element between [0, 0]
        // and the last logical corner. Callers use only logical entries.
        unsafe
        {
            values = MemoryMarshal.CreateReadOnlySpan(in matrix[0, 0], (int)length);
        }

        rowStride = (int)(transpose ? c : r);
        columnStride = (int)(transpose ? r : c);
        return true;
    }
}
