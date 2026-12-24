// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

public static partial class Matrix
{
    // The fewest rows and terms for which copying the columns of the right operand pays off. The rows of a transposed
    // left operand are copied as well if at least this many vectors of columns are multiplied at a time. With fewer,
    // copying only the right operand pays off once it has this size in bytes.
    private const int MinPackedRows = 16;
    private const int MinPackedTerms = 32;
    private const int MinPackedVectors = 4;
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
        var most = Math.Max(1, Math.Min(PanelWidth, MaxPackedElements / inner) / width);
        var vectors = Math.Min(most, covered / width);
        var copyLeft = step != 1 && vectors >= MinPackedVectors;
        // A stride of zero repeats one row, which is adjacent already.
        if (rows < MinPackedRows || inner < MinPackedTerms || rightStride == 0 || (step != 1 && !copyLeft &&
            (rightStride <= width || (long)right.Length * Unsafe.SizeOf<T>() < MinPackedSize)))
        {
            MultiplyTiles(left, right, destination, rows, covered, inner, alpha, beta, rowStride, step, rightStride);
            return covered;
        }

        // A tile reads one vector from each row of the right operand. In a large operand each of them is in another
        // cache line, and often in another page, and every four rows of the left operand read them all again. Copy
        // each vector of columns to adjacent storage first. The sums still have the same terms in the same order.
        using var buffer = new PooledBuffer<Vector<T>>(inner * vectors);
        using var copies = new PooledBuffer<T>(copyLeft ? 4 * inner : 0);
        for (var first = 0; first < covered;)
        {
            var count = Math.Min(most, (covered - first) / width);
            var panel = buffer.Values[..(inner * count)];
            for (var k = 0; k < inner; k++)
            {
                var row = right.Slice(k * rightStride + first, count * width);
                for (var j = 0; j < count; j++)
                {
                    panel[j * inner + k] = new Vector<T>(row[(j * width)..]);
                }
            }

            if (step == 1 || copyLeft)
            {
                MultiplyPanel(left, panel, destination, rows, first, inner, alpha, beta, rowStride, step,
                    copies.Values);
            }
            else
            {
                MultiplyPanelInPlace(left, panel, destination, rows, first, inner, alpha, beta, rowStride, step);
            }

            first += count * width;
        }

        return covered;
    }

    // Multiplies by copied columns, which are inner vectors for each tile. The copies have room for four rows of the
    // left operand if its elements are not adjacent.
    private static void MultiplyPanel<T>(ReadOnlySpan<T> left, ReadOnlySpan<Vector<T>> panel, TensorSpan<T> destination,
        int rows, int first, int inner, T alpha, T beta, int rowStride, int step, Span<T> copies)
        where T : struct, IFloatingPointIeee754<T>
    {
        var width = Vector<T>.Count;
        var columns = panel.Length / inner * width;
        var length = copies.Length / 4;
        var i = 0;
        for (; i <= rows - 4; i += 4)
        {
            var left0 = ReadRow(left, i * rowStride, inner, step, copies);
            var left1 = ReadRow(left, (i + 1) * rowStride, inner, step, copies[length..]);
            var left2 = ReadRow(left, (i + 2) * rowStride, inner, step, copies[(2 * length)..]);
            var left3 = ReadRow(left, (i + 3) * rowStride, inner, step, copies[(3 * length)..]);
            var row0 = destination.GetSpan([i, first], columns);
            var row1 = destination.GetSpan([i + 1, first], columns);
            var row2 = destination.GetSpan([i + 2, first], columns);
            var row3 = destination.GetSpan([i + 3, first], columns);
            for (var j = 0; j < columns; j += width)
            {
                SumTile(panel.Slice(j / width * inner, inner), left0, left1, left2, left3, out var sum0, out var sum1,
                    out var sum2, out var sum3);
                WriteBlock(row0[j..], sum0, alpha, beta);
                WriteBlock(row1[j..], sum1, alpha, beta);
                WriteBlock(row2[j..], sum2, alpha, beta);
                WriteBlock(row3[j..], sum3, alpha, beta);
            }
        }

        for (; i < rows; i++)
        {
            var values = ReadRow(left, i * rowStride, inner, step, copies);
            var row = destination.GetSpan([i, first], columns);
            for (var j = 0; j < columns; j += width)
            {
                var terms = panel.Slice(j / width * inner, values.Length);
                var sum = Vector<T>.Zero;
                for (var k = 0; k < terms.Length; k++)
                {
                    sum += terms[k] * values[k];
                }

                WriteBlock(row[j..], sum, alpha, beta);
            }
        }
    }

    // As MultiplyPanel does, but reads a left operand whose elements are not adjacent where they are. The same element
    // of each of the four rows is usually in one cache line, so a tile reads the operand's memory once.
    private static void MultiplyPanelInPlace<T>(ReadOnlySpan<T> left, ReadOnlySpan<Vector<T>> panel,
        TensorSpan<T> destination, int rows, int first, int inner, T alpha, T beta, int rowStride, int step)
        where T : struct, IFloatingPointIeee754<T>
    {
        var width = Vector<T>.Count;
        var columns = panel.Length / inner * width;
        var i = 0;
        for (; i <= rows - 4; i += 4)
        {
            var row0 = destination.GetSpan([i, first], columns);
            var row1 = destination.GetSpan([i + 1, first], columns);
            var row2 = destination.GetSpan([i + 2, first], columns);
            var row3 = destination.GetSpan([i + 3, first], columns);
            for (var j = 0; j < columns; j += width)
            {
                var terms = panel.Slice(j / width * inner, inner);
                var sum0 = Vector<T>.Zero;
                var sum1 = Vector<T>.Zero;
                var sum2 = Vector<T>.Zero;
                var sum3 = Vector<T>.Zero;
                for (var k = 0; k < terms.Length; k++)
                {
                    var b = terms[k];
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

        for (; i < rows; i++)
        {
            var row = destination.GetSpan([i, first], columns);
            for (var j = 0; j < columns; j += width)
            {
                var terms = panel.Slice(j / width * inner, inner);
                var sum = Vector<T>.Zero;
                for (var k = 0; k < terms.Length; k++)
                {
                    sum += terms[k] * left[i * rowStride + k * step];
                }

                WriteBlock(row[j..], sum, alpha, beta);
            }
        }
    }

    // Large products spend nearly all their time here. Every span is as long as the first one, so the loop needs no
    // bounds checks. In a method of its own, the sums also stay in registers.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void SumTile<T>(ReadOnlySpan<Vector<T>> terms, ReadOnlySpan<T> left0, ReadOnlySpan<T> left1,
        ReadOnlySpan<T> left2, ReadOnlySpan<T> left3, out Vector<T> result0, out Vector<T> result1,
        out Vector<T> result2, out Vector<T> result3) where T : struct, IFloatingPointIeee754<T>
    {
        left0 = left0[..terms.Length];
        left1 = left1[..terms.Length];
        left2 = left2[..terms.Length];
        left3 = left3[..terms.Length];
        var sum0 = Vector<T>.Zero;
        var sum1 = Vector<T>.Zero;
        var sum2 = Vector<T>.Zero;
        var sum3 = Vector<T>.Zero;
        for (var k = 0; k < terms.Length; k++)
        {
            var b = terms[k];
            sum0 += b * left0[k];
            sum1 += b * left1[k];
            sum2 += b * left2[k];
            sum3 += b * left3[k];
        }

        result0 = sum0;
        result1 = sum1;
        result2 = sum2;
        result3 = sum3;
    }

    // Returns the row that begins at an element, copied to the buffer unless its elements are adjacent.
    private static ReadOnlySpan<T> ReadRow<T>(ReadOnlySpan<T> values, int start, int length, int step, Span<T> buffer)
    {
        if (step == 1)
        {
            return values.Slice(start, length);
        }

        var copy = buffer[..length];
        for (var k = 0; k < copy.Length; k++)
        {
            copy[k] = values[start + k * step];
        }

        return copy;
    }

    // Each tile accumulates four rows by one vector of columns. Reuse the right vector
    // across four independent sums and apply the scales only after the whole inner product.
    private static void MultiplyTiles<T>(ReadOnlySpan<T> left, ReadOnlySpan<T> right, TensorSpan<T> destination,
        int rows, int columns, int inner, T alpha, T beta, int rowStride, int step, int rightStride)
        where T : struct, IFloatingPointIeee754<T>
    {
        var width = Vector<T>.Count;
        var i = 0;
        for (; i <= rows - 4; i += 4)
        {
            var row0 = destination.GetSpan([i, 0], columns);
            var row1 = destination.GetSpan([i + 1, 0], columns);
            var row2 = destination.GetSpan([i + 2, 0], columns);
            var row3 = destination.GetSpan([i + 3, 0], columns);
            for (var j = 0; j < columns; j += width)
            {
                var source = right[j..];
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
            var row = destination.GetSpan([i, 0], columns);
            for (var j = 0; j < columns; j += width)
            {
                var source = right[j..];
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
