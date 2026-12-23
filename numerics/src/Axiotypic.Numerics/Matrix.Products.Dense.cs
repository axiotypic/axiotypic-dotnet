// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

public static partial class Matrix
{
    // The fewest rows and terms, and the size in bytes of the right operand, for which copying its columns pays off.
    private const int MinPackedRows = 16;
    private const int MinPackedTerms = 32;
    private const int MinPackedSize = 1 << 20;

    // Limits the copied columns to a megabyte of doubles, unless one vector of columns needs more.
    private const int MaxPackedElements = 1 << 17;

    // Returns the number of leading columns that fill whole vectors, which are the ones written.
    private static int MultiplyDense<T>(ReadOnlySpan<T> left, ReadOnlySpan<T> right, TensorSpan<T> destination,
        int rows, int columns, int inner, T alpha, T beta, int rowStride, int step, int rightStride)
        where T : struct, IFloatingPointIeee754<T>
    {
        var width = Vector<T>.Count;
        var covered = columns - columns % width;
        if (rows < MinPackedRows || inner < MinPackedTerms || rightStride <= width ||
            (long)right.Length * Unsafe.SizeOf<T>() < MinPackedSize)
        {
            MultiplyTiles(left, right, destination, rows, 0, covered, inner, alpha, beta, rowStride, step,
                rightStride, 1);
            return covered;
        }

        // A tile reads one vector from each row of the right operand. In a large operand each of them is in another
        // cache line, and often in another page, and every four rows of the left operand read them all again. Copy
        // each vector of columns to adjacent storage first. The sums still have the same terms in the same order.
        var most = Math.Max(width, Math.Min(PanelWidth, MaxPackedElements / inner) / width * width);
        using var buffer = new PooledBuffer<T>(inner * Math.Min(most, covered));
        var panel = buffer.Values;
        for (var first = 0; first < covered;)
        {
            var count = Math.Min(most, covered - first);
            for (var k = 0; k < inner; k++)
            {
                var row = right.Slice(k * rightStride + first, count);
                for (var j = 0; j < count; j += width)
                {
                    new Vector<T>(row[j..]).CopyTo(panel[(j * inner + k * width)..]);
                }
            }

            MultiplyTiles(left, panel, destination, rows, first, count, inner, alpha, beta, rowStride, step,
                width, inner);
            first += count;
        }

        return covered;
    }

    // Each tile accumulates four rows by one vector of columns. Reuse the right vector
    // across four independent sums and apply the scales only after the whole inner product.
    // The vector of columns that starts at destination column first + j starts at right[j * columnStep].
    private static void MultiplyTiles<T>(ReadOnlySpan<T> left, ReadOnlySpan<T> right, TensorSpan<T> destination,
        int rows, int first, int columns, int inner, T alpha, T beta, int rowStride, int step, int rightStride,
        int columnStep) where T : struct, IFloatingPointIeee754<T>
    {
        var width = Vector<T>.Count;
        var i = 0;
        for (; i <= rows - 4; i += 4)
        {
            var row0 = destination.GetSpan([i, first], columns);
            var row1 = destination.GetSpan([i + 1, first], columns);
            var row2 = destination.GetSpan([i + 2, first], columns);
            var row3 = destination.GetSpan([i + 3, first], columns);
            for (var j = 0; j < columns; j += width)
            {
                var source = right[(j * columnStep)..];
                var sum0 = Vector<T>.Zero;
                var sum1 = Vector<T>.Zero;
                var sum2 = Vector<T>.Zero;
                var sum3 = Vector<T>.Zero;
                for (var k = 0; k < inner; k++)
                {
                    var b = new Vector<T>(source[(k * rightStride)..]);
                    var a = i * rowStride + k * step;
                    sum0 += b * left[a];
                    sum1 += b * left[a + rowStride];
                    sum2 += b * left[a + 2 * rowStride];
                    sum3 += b * left[a + 3 * rowStride];
                }

                WriteBlock(row0[j..], sum0, alpha, beta);
                WriteBlock(row1[j..], sum1, alpha, beta);
                WriteBlock(row2[j..], sum2, alpha, beta);
                WriteBlock(row3[j..], sum3, alpha, beta);
            }
        }

        // Handle the last one to three rows without reading past the last logical element.
        for (; i < rows; i++)
        {
            var row = destination.GetSpan([i, first], columns);
            for (var j = 0; j < columns; j += width)
            {
                var source = right[(j * columnStep)..];
                var sum = Vector<T>.Zero;
                for (var k = 0; k < inner; k++)
                {
                    sum += new Vector<T>(source[(k * rightStride)..]) * left[i * rowStride + k * step];
                }

                WriteBlock(row[j..], sum, alpha, beta);
            }
        }
    }

    private static void WriteBlock<T>(Span<T> output, Vector<T> sum, T alpha, T beta)
        where T : struct, IFloatingPointIeee754<T>
    {
        var result = sum * alpha;
        if (beta != T.Zero)
        {
            result += new Vector<T>(output) * beta;
        }

        result.CopyTo(output);
    }
}
