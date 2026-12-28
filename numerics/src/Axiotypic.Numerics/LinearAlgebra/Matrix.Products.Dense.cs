// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace Axiotypic.Numerics.LinearAlgebra;

public static partial class Matrix
{
    // The fewest rows, terms and scalar products for which copying the columns of the right operand pays off.
    private const int MinPackedRows = 16;
    private const int MinPackedTerms = 32;
    private const int MinPackedProducts = 10_000;

    // A tile sums the products of four rows and three vectors of columns. That keeps 12 sums, which is enough to start
    // as many operations at a time as common processors allow, and they fit in 16 registers with their factors.
    private const int TileRows = 4;
    private const int TileVectors = 3;

    // The terms, rows and columns to multiply at a time. The copied columns that one tile reads then fit in the first
    // level of cache, and the rows that share them fit in the second. The sums take at most a megabyte of doubles.
    private const int BlockTerms = 128;
    private const int BlockRows = 64;
    private const int BlockSumRows = 512;
    private const int BlockColumns = 256;

    // Returns the number of leading columns written. The caller writes the others.
    private static int MultiplyDense<T>(ReadOnlySpan<T> left, ReadOnlySpan<T> right, TensorSpan<T> destination,
        int rows, int columns, int inner, T alpha, T beta, int rowStride, int step, int rightStride)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (rows < MinPackedRows || inner < MinPackedTerms || (long)rows * inner * columns < MinPackedProducts)
        {
            var covered = columns - columns % Vector<T>.Count;
            MultiplyTiles(left, right, destination, rows, covered, inner, alpha, beta, rowStride, step, rightStride);
            return covered;
        }

        // Vector<T> usually has 256 bits even if the processor can work on 512. Narrow products gain nothing from more.
        if (Vector512.IsHardwareAccelerated && Vector512<T>.IsSupported && columns >= 2 * Vector512<T>.Count)
        {
            MultiplyBlocks<T, Vector512<T>, WideVectors<T>>(left, right, destination, rows, columns, inner, alpha,
                beta, rowStride, step, rightStride);
        }
        else
        {
            MultiplyBlocks<T, Vector<T>, NativeVectors<T>>(left, right, destination, rows, columns, inner, alpha,
                beta, rowStride, step, rightStride);
        }

        return columns;
    }

    // Each sum is split into blocks of terms, and its parts are added in order. The scales are applied only to the
    // whole sum. Columns that do not fill a vector are padded with zeros, and the padding is never written.
    private static void MultiplyBlocks<T, TVector, TVectors>(ReadOnlySpan<T> left, ReadOnlySpan<T> right,
        TensorSpan<T> destination, int rows, int columns, int inner, T alpha, T beta, int rowStride, int step,
        int rightStride)
        where T : struct, IFloatingPointIeee754<T>
        where TVector : struct
        where TVectors : struct, IVectorOperations<T, TVector>
    {
        var width = TVectors.Count;
        var mostColumns = Math.Min(columns, Math.Max(1, BlockColumns / (TileVectors * width)) * TileVectors * width);
        var mostVectors = (mostColumns + width - 1) / width;
        var mostTerms = Math.Min(inner, BlockTerms);
        using var panel = new PooledBuffer<TVector>(mostVectors * mostTerms);
        using var sums = new PooledBuffer<TVector>(Math.Min(RoundUp(rows), BlockSumRows) * mostVectors);
        var mostCopies = Math.Min(RoundUp(rows), BlockRows) * mostTerms;
        using var scratch = new PooledBuffer<T>(mostCopies + width);
        var copies = scratch.Values[..mostCopies];
        var partial = scratch.Values[mostCopies..];
        for (var column = 0; column < columns; column += mostColumns)
        {
            var count = Math.Min(mostColumns, columns - column);
            var vectors = (count + width - 1) / width;
            for (var top = 0; top < rows; top += BlockSumRows)
            {
                var height = Math.Min(BlockSumRows, rows - top);
                var blockSums = sums.Values[..(RoundUp(height) * vectors)];
                blockSums.Clear();
                // Repeated values can give a sum as many terms as an int can count, so never step past the last one.
                for (int first = 0, terms; first < inner; first += terms)
                {
                    terms = Math.Min(BlockTerms, inner - first);
                    var blockPanel = panel.Values[..(vectors * terms)];
                    if (top == 0 || inner > BlockTerms)
                    {
                        CopyColumns<T, TVector, TVectors>(right[(first * rightStride + column)..], blockPanel, count,
                            terms, rightStride, partial);
                    }

                    for (var i = 0; i < height; i += BlockRows)
                    {
                        AddBlock<T, TVector, TVectors>(left[((top + i) * rowStride + first * step)..], blockPanel,
                            blockSums[(i * vectors)..], Math.Min(BlockRows, height - i), vectors, terms, rowStride,
                            step, copies);
                    }
                }

                for (var i = 0; i < height; i++)
                {
                    WriteRow<T, TVector, TVectors>(destination.GetSpan([top + i, column], count),
                        blockSums.Slice(i * vectors, vectors), alpha, beta, partial);
                }
            }
        }
    }

    private static int RoundUp(int rows) => (rows + TileRows - 1) / TileRows * TileRows;

    // Copies each vector of columns to adjacent storage. Otherwise every four rows of the left operand would read
    // vectors that are each in another cache line, and often in another page.
    private static void CopyColumns<T, TVector, TVectors>(ReadOnlySpan<T> right, Span<TVector> panel, int columns,
        int terms, int rightStride, Span<T> partial)
        where T : struct, IFloatingPointIeee754<T>
        where TVector : struct
        where TVectors : struct, IVectorOperations<T, TVector>
    {
        var width = TVectors.Count;
        var whole = columns / width;
        partial.Clear();
        for (var k = 0; k < terms; k++)
        {
            var row = right.Slice(k * rightStride, columns);
            for (var j = 0; j < whole; j++)
            {
                panel[j * terms + k] = TVectors.Load(row[(j * width)..]);
            }

            if (whole * width < columns)
            {
                row[(whole * width)..].CopyTo(partial);
                panel[whole * terms + k] = TVectors.Load(partial);
            }
        }
    }

    // Adds the products of a few rows and the copied columns to the sums.
    private static void AddBlock<T, TVector, TVectors>(ReadOnlySpan<T> left, ReadOnlySpan<TVector> panel,
        Span<TVector> sums, int rows, int vectors, int terms, int rowStride, int step, Span<T> copies)
        where T : struct, IFloatingPointIeee754<T>
        where TVector : struct
        where TVectors : struct, IVectorOperations<T, TVector>
    {
        // Rows whose elements are adjacent stay where they are. Copy the others if there are enough columns to use the
        // copies. Also copy the rows of a last tile that has too few, and add rows of zeros to it.
        var inPlace = step == 1 || vectors < TileVectors ? rows / TileRows * TileRows : 0;
        if (inPlace < rows)
        {
            CopyRows(left[(inPlace * rowStride)..], copies.Slice(inPlace * terms, (RoundUp(rows) - inPlace) * terms),
                rows - inPlace, terms, rowStride, step);
        }

        for (var j = 0; j < vectors;)
        {
            var count = vectors - j >= TileVectors ? TileVectors : 1;
            var columns = panel.Slice(j * terms, count * terms);
            for (var i = 0; i < rows; i += TileRows)
            {
                var tile = i < inPlace ? left[(i * rowStride)..] : copies[(i * terms)..];
                var stride = i < inPlace ? rowStride : terms;
                if (count == TileVectors)
                {
                    AddTile<T, TVector, TVectors>(columns, tile, stride, sums[(i * vectors + j)..], vectors);
                }
                else if (i < inPlace && step != 1)
                {
                    AddStridedTile<T, TVector, TVectors>(columns, tile, stride, step, sums[(i * vectors + j)..],
                        vectors);
                }
                else
                {
                    AddNarrowTile<T, TVector, TVectors>(columns, tile, stride, sums[(i * vectors + j)..], vectors);
                }
            }

            j += count;
        }
    }

    // Copies the elements of each row to adjacent storage, and fills the rest of the output with zeros. The same
    // element of adjacent rows is usually in one cache line, so four rows at a time are copied faster than one.
    private static void CopyRows<T>(ReadOnlySpan<T> left, Span<T> copies, int rows, int terms, int rowStride, int step)
        where T : struct, IFloatingPointIeee754<T>
    {
        var i = 0;
        for (; i <= rows - TileRows; i += TileRows)
        {
            var row0 = copies.Slice(i * terms, terms);
            var row1 = copies.Slice((i + 1) * terms, row0.Length);
            var row2 = copies.Slice((i + 2) * terms, row0.Length);
            var row3 = copies.Slice((i + 3) * terms, row0.Length);
            var a = i * rowStride;
            for (var k = 0; k < row0.Length; k++)
            {
                row0[k] = left[a];
                row1[k] = left[a + rowStride];
                row2[k] = left[a + 2 * rowStride];
                row3[k] = left[a + 3 * rowStride];
                a += step;
            }
        }

        for (; i < rows; i++)
        {
            var row = copies.Slice(i * terms, terms);
            for (var k = 0; k < row.Length; k++)
            {
                row[k] = left[i * rowStride + k * step];
            }
        }

        copies[(rows * terms)..].Clear();
    }

    // Large products spend nearly all their time here. Every span is as long as the first one, so the loop needs no
    // bounds checks. In a method of its own, the sums also stay in registers.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AddTile<T, TVector, TVectors>(ReadOnlySpan<TVector> columns, ReadOnlySpan<T> left, int stride,
        Span<TVector> sums, int vectors)
        where T : struct, IFloatingPointIeee754<T>
        where TVector : struct
        where TVectors : struct, IVectorOperations<T, TVector>
    {
        var terms = columns.Length / TileVectors;
        var right0 = columns[..terms];
        var right1 = columns.Slice(terms, right0.Length);
        var right2 = columns.Slice(2 * terms, right0.Length);
        var left0 = left[..right0.Length];
        var left1 = left.Slice(stride, right0.Length);
        var left2 = left.Slice(2 * stride, right0.Length);
        var left3 = left.Slice(3 * stride, right0.Length);
        TVector sum00 = default, sum01 = default, sum02 = default;
        TVector sum10 = default, sum11 = default, sum12 = default;
        TVector sum20 = default, sum21 = default, sum22 = default;
        TVector sum30 = default, sum31 = default, sum32 = default;
        for (var k = 0; k < right0.Length; k++)
        {
            var b0 = right0[k];
            var b1 = right1[k];
            var b2 = right2[k];
            sum00 = TVectors.AddProduct(sum00, b0, left0[k]);
            sum01 = TVectors.AddProduct(sum01, b1, left0[k]);
            sum02 = TVectors.AddProduct(sum02, b2, left0[k]);
            sum10 = TVectors.AddProduct(sum10, b0, left1[k]);
            sum11 = TVectors.AddProduct(sum11, b1, left1[k]);
            sum12 = TVectors.AddProduct(sum12, b2, left1[k]);
            sum20 = TVectors.AddProduct(sum20, b0, left2[k]);
            sum21 = TVectors.AddProduct(sum21, b1, left2[k]);
            sum22 = TVectors.AddProduct(sum22, b2, left2[k]);
            sum30 = TVectors.AddProduct(sum30, b0, left3[k]);
            sum31 = TVectors.AddProduct(sum31, b1, left3[k]);
            sum32 = TVectors.AddProduct(sum32, b2, left3[k]);
        }

        AddSums<T, TVector, TVectors>(sums, sum00, sum01, sum02);
        AddSums<T, TVector, TVectors>(sums[vectors..], sum10, sum11, sum12);
        AddSums<T, TVector, TVectors>(sums[(2 * vectors)..], sum20, sum21, sum22);
        AddSums<T, TVector, TVectors>(sums[(3 * vectors)..], sum30, sum31, sum32);
    }

    private static void AddSums<T, TVector, TVectors>(Span<TVector> sums, TVector x, TVector y, TVector z)
        where T : struct, IFloatingPointIeee754<T>
        where TVector : struct
        where TVectors : struct, IVectorOperations<T, TVector>
    {
        sums[2] = TVectors.Add(sums[2], z);
        sums[1] = TVectors.Add(sums[1], y);
        sums[0] = TVectors.Add(sums[0], x);
    }

    // As AddTile does, for one vector of columns that is left over.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AddNarrowTile<T, TVector, TVectors>(ReadOnlySpan<TVector> columns, ReadOnlySpan<T> left,
        int stride, Span<TVector> sums, int vectors)
        where T : struct, IFloatingPointIeee754<T>
        where TVector : struct
        where TVectors : struct, IVectorOperations<T, TVector>
    {
        var left0 = left[..columns.Length];
        var left1 = left.Slice(stride, columns.Length);
        var left2 = left.Slice(2 * stride, columns.Length);
        var left3 = left.Slice(3 * stride, columns.Length);
        TVector sum0 = default, sum1 = default, sum2 = default, sum3 = default;
        for (var k = 0; k < columns.Length; k++)
        {
            var b = columns[k];
            sum0 = TVectors.AddProduct(sum0, b, left0[k]);
            sum1 = TVectors.AddProduct(sum1, b, left1[k]);
            sum2 = TVectors.AddProduct(sum2, b, left2[k]);
            sum3 = TVectors.AddProduct(sum3, b, left3[k]);
        }

        AddColumn<T, TVector, TVectors>(sums, vectors, sum0, sum1, sum2, sum3);
    }

    // As AddNarrowTile does, for rows whose elements are not adjacent.
    private static void AddStridedTile<T, TVector, TVectors>(ReadOnlySpan<TVector> columns, ReadOnlySpan<T> left,
        int stride, int step, Span<TVector> sums, int vectors)
        where T : struct, IFloatingPointIeee754<T>
        where TVector : struct
        where TVectors : struct, IVectorOperations<T, TVector>
    {
        TVector sum0 = default, sum1 = default, sum2 = default, sum3 = default;
        for (var k = 0; k < columns.Length; k++)
        {
            var b = columns[k];
            var a = k * step;
            sum0 = TVectors.AddProduct(sum0, b, left[a]);
            sum1 = TVectors.AddProduct(sum1, b, left[a + stride]);
            sum2 = TVectors.AddProduct(sum2, b, left[a + 2 * stride]);
            sum3 = TVectors.AddProduct(sum3, b, left[a + 3 * stride]);
        }

        AddColumn<T, TVector, TVectors>(sums, vectors, sum0, sum1, sum2, sum3);
    }

    private static void AddColumn<T, TVector, TVectors>(Span<TVector> sums, int vectors, TVector sum0, TVector sum1,
        TVector sum2, TVector sum3)
        where T : struct, IFloatingPointIeee754<T>
        where TVector : struct
        where TVectors : struct, IVectorOperations<T, TVector>
    {
        sums[0] = TVectors.Add(sums[0], sum0);
        sums[vectors] = TVectors.Add(sums[vectors], sum1);
        sums[2 * vectors] = TVectors.Add(sums[2 * vectors], sum2);
        sums[3 * vectors] = TVectors.Add(sums[3 * vectors], sum3);
    }

    private static void WriteRow<T, TVector, TVectors>(Span<T> output, ReadOnlySpan<TVector> sums, T alpha, T beta,
        Span<T> partial)
        where T : struct, IFloatingPointIeee754<T>
        where TVector : struct
        where TVectors : struct, IVectorOperations<T, TVector>
    {
        var width = TVectors.Count;
        var j = 0;
        for (; output.Length >= width; output = output[width..])
        {
            TVectors.Write(output, sums[j++], alpha, beta);
        }

        if (output.Length > 0)
        {
            output.CopyTo(partial);
            TVectors.Write(partial, sums[j], alpha, beta);
            partial[..output.Length].CopyTo(output);
        }
    }

    // The operations of the product on one type of vector, so that the same code serves each width.
    private interface IVectorOperations<T, TVector>
        where T : struct, IFloatingPointIeee754<T>
        where TVector : struct
    {
        static abstract int Count { get; }

        static abstract TVector Load(ReadOnlySpan<T> values);

        static abstract TVector Add(TVector x, TVector y);

        /// <summary>Adds a multiple of a vector to a sum, with one rounding where the processor can.</summary>
        static abstract TVector AddProduct(TVector sum, TVector x, T y);

        /// <summary>Writes alpha times the sum, plus beta times the output unless beta is zero.</summary>
        static abstract void Write(Span<T> output, TVector sum, T alpha, T beta);
    }

    private readonly struct NativeVectors<T> : IVectorOperations<T, Vector<T>>
        where T : struct, IFloatingPointIeee754<T>
    {
        public static int Count => Vector<T>.Count;

        public static Vector<T> Load(ReadOnlySpan<T> values) => new(values);

        public static Vector<T> Add(Vector<T> x, Vector<T> y) => x + y;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector<T> AddProduct(Vector<T> sum, Vector<T> x, T y)
        {
            var factor = new Vector<T>(y);
            if (typeof(T) == typeof(double))
            {
                return Vector.MultiplyAddEstimate(x.As<T, double>(), factor.As<T, double>(), sum.As<T, double>())
                    .As<double, T>();
            }

            if (typeof(T) == typeof(float))
            {
                return Vector.MultiplyAddEstimate(x.As<T, float>(), factor.As<T, float>(), sum.As<T, float>())
                    .As<float, T>();
            }

            return sum + x * factor;
        }

        public static void Write(Span<T> output, Vector<T> sum, T alpha, T beta)
            => WriteBlock(output, sum, alpha, beta);
    }

    private readonly struct WideVectors<T> : IVectorOperations<T, Vector512<T>>
        where T : struct, IFloatingPointIeee754<T>
    {
        public static int Count => Vector512<T>.Count;

        public static Vector512<T> Load(ReadOnlySpan<T> values) => Vector512.Create(values);

        public static Vector512<T> Add(Vector512<T> x, Vector512<T> y) => x + y;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector512<T> AddProduct(Vector512<T> sum, Vector512<T> x, T y)
        {
            var factor = Vector512.Create(y);
            if (typeof(T) == typeof(double))
            {
                return Vector512.MultiplyAddEstimate(x.AsDouble(), factor.AsDouble(), sum.AsDouble()).As<double, T>();
            }

            if (typeof(T) == typeof(float))
            {
                return Vector512.MultiplyAddEstimate(x.AsSingle(), factor.AsSingle(), sum.AsSingle()).As<float, T>();
            }

            return sum + x * factor;
        }

        public static void Write(Span<T> output, Vector512<T> sum, T alpha, T beta)
        {
            var result = sum * alpha;
            if (beta != T.Zero)
            {
                result += Vector512.Create((ReadOnlySpan<T>)output) * beta;
            }

            result.CopyTo(output);
        }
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
