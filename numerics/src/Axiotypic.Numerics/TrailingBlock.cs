// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace Axiotypic.Numerics;

/// <summary>Subtracts the products of a block of finished columns from the part of a matrix that remains.</summary>
/// <remarks>
/// The columns of a block hold the left factor below the diagonal, and its rows hold the right factor above it. Each
/// entry that remains loses its products one at a time, in the order of the columns of the block, with one rounding each.
/// The result is therefore the same as if each column had been subtracted once it was finished, for every block width
/// and vector width.
/// </remarks>
internal static class TrailingBlock
{
    /// <summary>The number of rows after the block must be a multiple of this.</summary>
    public const int TileRows = 4;

    /// <summary>The number of columns after the block must be a multiple of this.</summary>
    /// <remarks>A tile has three vectors, so it has 6, 12 or 24 columns.</remarks>
    public const int ColumnMultiple = 24;

    private const int TileVectors = 3;

    // The columns to copy at a time, so that they stay in the second level of cache.
    private const int BlockColumns = 20 * ColumnMultiple;

    /// <summary>Subtracts the products of the columns from start to end from the entries after them.</summary>
    /// <param name="values">The matrix in row-major order.</param>
    /// <param name="columns">The number of columns of the matrix.</param>
    /// <param name="start">The first row and column of the block.</param>
    /// <param name="end">The first row and column after the block.</param>
    /// <param name="bottom">The end of the rows to subtract from.</param>
    /// <param name="toDiagonal">For a symmetric matrix, whether each tile of columns needs only the rows down to its own
    /// diagonal. The entries that this changes below the diagonal are not meaningful.</param>
    /// <param name="cancellationToken">Is checked for each group of up to 480 columns.</param>
    public static void Subtract(double[] values, int columns, int start, int end, int bottom, bool toDiagonal = false,
        CancellationToken cancellationToken = default)
    {
        if (Vector512.IsHardwareAccelerated)
        {
            Subtract<Vector512<double>, Lanes512>(values, columns, start, end, bottom, toDiagonal, cancellationToken);
        }
        else if (Vector256.IsHardwareAccelerated)
        {
            Subtract<Vector256<double>, Lanes256>(values, columns, start, end, bottom, toDiagonal, cancellationToken);
        }
        else
        {
            Subtract<Vector128<double>, Lanes128>(values, columns, start, end, bottom, toDiagonal, cancellationToken);
        }
    }

    private static void Subtract<TVector, TLanes>(double[] values, int columns, int start, int end, int bottom,
        bool toDiagonal, CancellationToken cancellationToken)
        where TVector : struct where TLanes : IDoubleLanes<TVector>
    {
        var terms = end - start;
        var width = TLanes.Count;
        var tileColumns = TileVectors * width;
        using var panel = new PooledBuffer<TVector>(Math.Min(BlockColumns, columns - end) / width * terms);
        for (int first = end, last; first < columns; first = last)
        {
            cancellationToken.ThrowIfCancellationRequested();
            last = Math.Min(first + BlockColumns, columns);

            // Copy the rows of the block so that each vector of columns is in adjacent storage.
            for (var k = 0; k < terms; k++)
            {
                var row = values.AsSpan((start + k) * columns + first, last - first);
                for (var j = 0; j < row.Length / width; j++)
                {
                    panel.Values[j * terms + k] = TLanes.Load(row[(j * width)..]);
                }
            }

            // Go along the rows. In a large matrix each row is in another page, so going down the columns is slow.
            for (var i = end; i < (toDiagonal ? last : bottom); i += TileRows)
            {
                var skipped = toDiagonal && i > first ? (i - first) / tileColumns * tileColumns : 0;
                for (var j = skipped; j < last - first; j += tileColumns)
                {
                    SubtractTile<TVector, TLanes>(panel.Values.Slice(j / width * terms, TileVectors * terms),
                        values.AsSpan(i * columns + start), values.AsSpan(i * columns + first + j), columns);
                }
            }
        }
    }

    // Large factorizations spend most of their time here. Every span that the loop reads is as long as the first one,
    // so it needs no bounds checks. In a method of its own, the sums also stay in registers.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void SubtractTile<TVector, TLanes>(ReadOnlySpan<TVector> panel, ReadOnlySpan<double> lower,
        Span<double> output, int stride)
        where TVector : struct where TLanes : IDoubleLanes<TVector>
    {
        var right0 = panel[..(panel.Length / TileVectors)];
        var right1 = panel.Slice(right0.Length, right0.Length);
        var right2 = panel.Slice(2 * right0.Length, right0.Length);
        var left0 = lower[..right0.Length];
        var left1 = lower.Slice(stride, right0.Length);
        var left2 = lower.Slice(2 * stride, right0.Length);
        var left3 = lower.Slice(3 * stride, right0.Length);
        var (sum00, sum01, sum02) = LoadRow<TVector, TLanes>(output);
        var (sum10, sum11, sum12) = LoadRow<TVector, TLanes>(output[stride..]);
        var (sum20, sum21, sum22) = LoadRow<TVector, TLanes>(output[(2 * stride)..]);
        var (sum30, sum31, sum32) = LoadRow<TVector, TLanes>(output[(3 * stride)..]);
        for (var k = 0; k < right0.Length; k++)
        {
            var b0 = right0[k];
            var b1 = right1[k];
            var b2 = right2[k];
            var a = TLanes.Create(-left0[k]);
            sum00 = TLanes.FusedMultiplyAdd(b0, a, sum00);
            sum01 = TLanes.FusedMultiplyAdd(b1, a, sum01);
            sum02 = TLanes.FusedMultiplyAdd(b2, a, sum02);
            a = TLanes.Create(-left1[k]);
            sum10 = TLanes.FusedMultiplyAdd(b0, a, sum10);
            sum11 = TLanes.FusedMultiplyAdd(b1, a, sum11);
            sum12 = TLanes.FusedMultiplyAdd(b2, a, sum12);
            a = TLanes.Create(-left2[k]);
            sum20 = TLanes.FusedMultiplyAdd(b0, a, sum20);
            sum21 = TLanes.FusedMultiplyAdd(b1, a, sum21);
            sum22 = TLanes.FusedMultiplyAdd(b2, a, sum22);
            a = TLanes.Create(-left3[k]);
            sum30 = TLanes.FusedMultiplyAdd(b0, a, sum30);
            sum31 = TLanes.FusedMultiplyAdd(b1, a, sum31);
            sum32 = TLanes.FusedMultiplyAdd(b2, a, sum32);
        }

        StoreRow<TVector, TLanes>(output, sum00, sum01, sum02);
        StoreRow<TVector, TLanes>(output[stride..], sum10, sum11, sum12);
        StoreRow<TVector, TLanes>(output[(2 * stride)..], sum20, sum21, sum22);
        StoreRow<TVector, TLanes>(output[(3 * stride)..], sum30, sum31, sum32);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static (TVector, TVector, TVector) LoadRow<TVector, TLanes>(ReadOnlySpan<double> row)
        where TVector : struct where TLanes : IDoubleLanes<TVector>
        => (TLanes.Load(row), TLanes.Load(row[TLanes.Count..]), TLanes.Load(row[(2 * TLanes.Count)..]));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void StoreRow<TVector, TLanes>(Span<double> row, TVector x, TVector y, TVector z)
        where TVector : struct where TLanes : IDoubleLanes<TVector>
    {
        TLanes.Store(x, row);
        TLanes.Store(y, row[TLanes.Count..]);
        TLanes.Store(z, row[(2 * TLanes.Count)..]);
    }
}
