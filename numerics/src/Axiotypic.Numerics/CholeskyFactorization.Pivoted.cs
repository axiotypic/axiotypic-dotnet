// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace Axiotypic.Numerics;

public sealed partial class CholeskyFactorization
{
    // The number of columns to factor before their products are subtracted from the rest of the matrix.
    private const int PivotedBlockWidth = 48;

    // A tile is four rows by three vectors, so it has 6, 12 or 24 columns. The number of columns after each block is a
    // multiple of 24, so whole tiles always cover them.
    private const int TileRows = 4;
    private const int TileVectors = 3;
    private const int MostTileColumns = 24;

    // Each entry of L starts as an entry of the matrix. The products of the earlier columns are subtracted one at a
    // time, in order, with one rounding each. The blocks change only when that happens. The factor, the choice of each
    // pivot and any exception are therefore the same for every block width and vector width.
    internal static (CholeskyFactorization Factor, int[] Permutation) CreatePivoted<T>(
        in ReadOnlyTensorSpan<T> matrix, double relativeTolerance, CancellationToken cancellationToken)
        where T : struct, INumberBase<T>
    {
        if (!double.IsFinite(relativeTolerance) || relativeTolerance < 0 || relativeTolerance >= 1)
        {
            throw new ArgumentOutOfRangeException(nameof(relativeTolerance));
        }

        var (n, _) = DenseMatrix.Shape(matrix, square: true);
        _ = checked(n * n); // A larger matrix does not fit in an array, so do not read it.
        using var scratch = new PooledBuffer<double>(2 * n);
        var original = scratch.Values[..n];
        var residuals = scratch.Values[n..];
        for (var i = 0; i < n; i++)
        {
            var diagonal = DenseMatrix.Read(matrix[i, i], nameof(matrix));
            if (diagonal <= 0)
            {
                throw new NumericsArgumentException("The diagonal must be positive.", nameof(matrix));
            }

            original[i] = residuals[i] = diagonal;
        }

        cancellationToken.ThrowIfCancellationRequested();

        // The rows above the diagonal hold the part of the matrix that remains, and then the columns of L. Each column
        // of an invalid matrix is read only once it is needed, so that the first fault in the order of the pivots is
        // reported. A single block needs no other column before then.
        var values = new double[n * n];
        var isValid = TryCopy(matrix, n, values, cancellationToken) && IsSymmetric(values, n, cancellationToken);
        var scales = isValid ? ChooseScales(original, n, 1) : null;
        if (scales is not null)
        {
            ScaleMatrix(values, n, scales, cancellationToken);
            CopyDiagonal(values, original, residuals);
        }

        var permutation = DenseMatrix.IdentityPermutation(n);
        if (!TryFactorPivoted(matrix, relativeTolerance, isValid, values, original, residuals, scales, permutation,
            cancellationToken))
        {
            // The matrix is not positive definite. Without scales the entry that overflowed can be finite, and another
            // fault is then found later. Report the one that is found without them.
            if (scales is not null && TryCopy(matrix, n, values, cancellationToken))
            {
                CopyDiagonal(values, original, residuals);
                TryFactorPivoted(matrix, relativeTolerance, isValid, values, original, residuals, scales: null,
                    permutation, cancellationToken);
            }

            ThrowNotPositiveDefinite();
        }

        if (scales is not null)
        {
            RestoreFactor(values, n, scales, cancellationToken);
        }

        return (new CholeskyFactorization(values, n), permutation);
    }

    private static void CopyDiagonal(ReadOnlySpan<double> values, Span<double> original, Span<double> residuals)
    {
        for (var i = 0; i < original.Length; i++)
        {
            original[i] = residuals[i] = values[i * (original.Length + 1)];
        }
    }

    // Replaces the matrix with its factor, and reorders the permutation and the scales with the rows. Returns false if
    // an entry of the factor is not finite.
    private static bool TryFactorPivoted<T>(in ReadOnlyTensorSpan<T> matrix, double relativeTolerance, bool isValid,
        double[] values, Span<double> original, Span<double> residuals, double[]? scales, int[] permutation,
        CancellationToken cancellationToken) where T : struct, INumberBase<T>
    {
        var n = permutation.Length;
        // Without vectors the blocks cost more than they save.
        var width = isValid && Vector128.IsHardwareAccelerated ? PivotedBlockWidth : n;
        var start = 0;
        var end = Math.Min(n, width + n % MostTileColumns);
        while (true)
        {
            for (var i = start; i < end; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var pivot = FindPivot(residuals, original, i, relativeTolerance);
                if (pivot < 0)
                {
                    throw new NumericsArgumentException(
                        $"No remaining diagonal exceeds the relative tolerance at pivot {i}.", nameof(matrix));
                }

                if (pivot != i)
                {
                    (permutation[i], permutation[pivot]) = (permutation[pivot], permutation[i]);
                    (original[i], original[pivot]) = (original[pivot], original[i]);
                    (residuals[i], residuals[pivot]) = (residuals[pivot], residuals[i]);
                    if (scales is not null)
                    {
                        (scales[i], scales[pivot]) = (scales[pivot], scales[i]);
                    }

                    Swap(values, n, start, i, pivot);
                }

                if (!isValid)
                {
                    ReadColumn(matrix, permutation.AsSpan(i + 1), permutation[i], values.AsSpan(i * n + i + 1));
                }

                if (!FactorColumn(values, n, start, i, residuals))
                {
                    return false;
                }
            }

            CopyMirrorImage(values, n, start, end, toLower: true);
            if (end == n)
            {
                break;
            }

            if (Vector512.IsHardwareAccelerated)
            {
                SubtractBlock<Vector512<double>, Lanes512>(values, n, start, end, cancellationToken);
            }
            else if (Vector256.IsHardwareAccelerated)
            {
                SubtractBlock<Vector256<double>, Lanes256>(values, n, start, end, cancellationToken);
            }
            else
            {
                SubtractBlock<Vector128<double>, Lanes128>(values, n, start, end, cancellationToken);
            }

            start = end;
            end = Math.Min(n, start + width);
        }

        if (start > 0)
        {
            // Later pivots reordered only the rows of L, so its mirror image is out of date in all but the last block.
            CopyMirrorImage(values, n, 0, start, toLower: false);
        }

        return true;
    }

    // Returns the first row with the largest ratio, or -1 if none exceeds the tolerance.
    private static int FindPivot(ReadOnlySpan<double> residuals, ReadOnlySpan<double> original, int start,
        double relativeTolerance)
    {
        var best = relativeTolerance;
        var pivot = -1;
        for (var i = start; i < residuals.Length; i++)
        {
            var ratio = residuals[i] / original[i];
            if (ratio > best)
            {
                best = ratio;
                pivot = i;
            }
        }

        return pivot;
    }

    // Exchanges two of the rows that remain, and the same columns. Finished blocks hold L below the diagonal. The
    // current block, from the given start, holds its mirror image above, as does the part of the matrix that remains.
    private static void Swap(double[] values, int n, int start, int first, int second)
    {
        SwapEntries(values.AsSpan(first * n, start), values.AsSpan(second * n, start));
        for (var i = start; i < first; i++)
        {
            ref var entry = ref values[i * n + second];
            (values[i * n + first], entry) = (entry, values[i * n + first]);
        }

        for (var i = first + 1; i < second; i++)
        {
            ref var entry = ref values[i * n + second];
            (values[first * n + i], entry) = (entry, values[first * n + i]);
        }

        var rest = n - second - 1;
        SwapEntries(values.AsSpan(first * n + second + 1, rest), values.AsSpan(second * n + second + 1, rest));
    }

    private static void SwapEntries(Span<double> x, Span<double> y)
    {
        for (var i = 0; i < x.Length && i < y.Length; i++)
        {
            (x[i], y[i]) = (y[i], x[i]);
        }
    }

    // Returns false, and leaves the copy incomplete, if an entry is not finite or its conversion fails.
    private static bool TryCopy<T>(in ReadOnlyTensorSpan<T> matrix, int n, double[] values,
        CancellationToken cancellationToken) where T : struct, INumberBase<T>
    {
        const int MostRows = 32;
        for (var start = 0; start < n; start += MostRows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rows = Math.Min(MostRows, n - start);
            try
            {
                if (rows == n)
                {
                    // If the matrix is small, a slice or another copy of the view takes longer than the rest.
                    DenseMatrix.CopyTo(matrix, n, n, values);
                }
                else
                {
                    DenseMatrix.CopyTo(matrix.Slice([start..(start + rows), 0..]), rows, n,
                        values.AsSpan(start * n, rows * n));
                }
            }
#pragma warning disable CA1031 // The caller's number type can throw anything. ReadColumn repeats what matters.
            catch (Exception)
#pragma warning restore CA1031
            {
                return false;
            }
        }

        return true;
    }

    // Reads the given rows of a column, and checks them against its mirror image.
    private static void ReadColumn<T>(in ReadOnlyTensorSpan<T> matrix, ReadOnlySpan<int> rows, int column,
        Span<double> entries) where T : struct, INumberBase<T>
    {
        for (var i = 0; i < rows.Length; i++)
        {
            entries[i] = DenseMatrix.Read(matrix[rows[i], column], nameof(matrix));
            if (entries[i] != DenseMatrix.Read(matrix[column, rows[i]], nameof(matrix)))
            {
                throw new NumericsArgumentException("The matrix must be symmetric.", nameof(matrix));
            }
        }
    }

    // Finishes one column of L from the columns of its block, and subtracts its squares from the residuals. Returns
    // false if an entry is not finite.
    private static bool FactorColumn(double[] values, int n, int start, int column, Span<double> residuals)
    {
        var pivot = Math.Sqrt(residuals[column]);
        values[column * n + column] = pivot;
        residuals = residuals[(column + 1)..];
        var entries = values.AsSpan(column * n + column + 1, residuals.Length);
        for (var k = start; k < column; k++)
        {
            VectorKernels.FusedMultiplyAdd(values.AsSpan(k * n + column + 1, entries.Length), -values[k * n + column],
                entries, entries);
        }

        for (var i = 0; i < entries.Length; i++)
        {
            var entry = entries[i] / pivot;
            if (!double.IsFinite(entry))
            {
                return false;
            }

            entries[i] = entry;
            residuals[i] = Math.FusedMultiplyAdd(-entry, entry, residuals[i]);
        }

        return true;
    }

    // Copies the given columns of L between the two places that hold them, a few rows at a time. A column has each
    // entry in another cache line, and its mirror image has them side by side.
    private static void CopyMirrorImage(double[] values, int n, int start, int end, bool toLower)
    {
        const int TileWidth = 16;
        for (var top = start; top < n; top += TileWidth)
        {
            var bottom = Math.Min(n, top + TileWidth);
            for (var k = start; k < Math.Min(end, bottom); k++)
            {
                for (var i = Math.Max(top, k + 1); i < bottom; i++)
                {
                    if (toLower)
                    {
                        values[i * n + k] = values[k * n + i];
                    }
                    else
                    {
                        values[k * n + i] = values[i * n + k];
                    }
                }
            }
        }
    }

    // Subtracts the products of a block of columns of L from the part of the matrix that remains. Each tile of columns
    // needs the rows down to its own diagonal. The entries below it in the last tiles are not used again.
    private static void SubtractBlock<TVector, TLanes>(double[] values, int n, int start, int end,
        CancellationToken cancellationToken)
        where TVector : struct where TLanes : IDoubleLanes<TVector>
    {
        var terms = end - start;
        var width = TLanes.Count;
        using var panel = new PooledBuffer<TVector>(TileVectors * terms);
        for (var column = end; column < n; column += TileVectors * width)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Copy the columns of the tile to adjacent storage, because each of these rows is in another page.
            for (var k = 0; k < terms; k++)
            {
                var row = values.AsSpan((start + k) * n + column, TileVectors * width);
                for (var j = 0; j < TileVectors; j++)
                {
                    panel.Values[j * terms + k] = TLanes.Load(row[(j * width)..]);
                }
            }

            for (var i = end; i < column + TileVectors * width; i += TileRows)
            {
                SubtractTile<TVector, TLanes>(panel.Values, values.AsSpan(i * n + start),
                    values.AsSpan(i * n + column), n);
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
