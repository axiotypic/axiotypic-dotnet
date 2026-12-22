// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public static partial class Matrix
{
    // Each tile accumulates four rows by one vector of columns. Reuse the right vector
    // across four independent sums and apply the scales only after the whole inner product.
    private static void MultiplyDense<T>(ReadOnlySpan<T> left, ReadOnlySpan<T> right, TensorSpan<T> destination,
        int rows, int columns, int inner, T alpha, T beta, int rowStride, int step, int rightStride)
        where T : struct, IFloatingPointIeee754<T>
    {
        var width = Vector<T>.Count;
        var covered = columns - columns % width;
        var i = 0;
        for (; i <= rows - 4; i += 4)
        {
            var row0 = destination.GetSpan([i, 0], columns);
            var row1 = destination.GetSpan([i + 1, 0], columns);
            var row2 = destination.GetSpan([i + 2, 0], columns);
            var row3 = destination.GetSpan([i + 3, 0], columns);
            for (var j = 0; j < covered; j += width)
            {
                var sum0 = Vector<T>.Zero;
                var sum1 = Vector<T>.Zero;
                var sum2 = Vector<T>.Zero;
                var sum3 = Vector<T>.Zero;
                for (var k = 0; k < inner; k++)
                {
                    var b = new Vector<T>(right[(k * rightStride + j)..]);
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
            for (var j = 0; j < covered; j += width)
            {
                var sum = Vector<T>.Zero;
                for (var k = 0; k < inner; k++)
                {
                    sum += new Vector<T>(right[(k * rightStride + j)..]) * left[i * rowStride + k * step];
                }

                WriteBlock(row[j..], sum, alpha, beta);
            }
        }

        if (covered == columns)
        {
            return;
        }

        for (i = 0; i < rows; i++)
        {
            for (var j = covered; j < columns; j++)
            {
                var sum = T.Zero;
                for (var k = 0; k < inner; k++)
                {
                    sum += left[i * rowStride + k * step] * right[k * rightStride + j];
                }

                WriteProduct(ref destination[i, j], sum, alpha, beta);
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
