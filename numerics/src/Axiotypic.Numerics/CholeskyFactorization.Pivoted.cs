// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.Intrinsics;

namespace Axiotypic.Numerics;

public sealed partial class CholeskyFactorization
{
    // The number of columns to factor before their products are subtracted from the rest of the matrix.
    private const int PivotedBlockWidth = 48;

    // Each entry of L starts as an entry of the matrix. The products of the earlier columns are subtracted one at a
    // time, in order, with one rounding each. The blocks change only when that happens. The factor, the choice of each
    // pivot and any exception are therefore the same for every block width and vector width.
    //
    // With a triangle, the other one is not read. Without one, both are read and must agree.
    internal static (CholeskyFactorization Factor, int[] Permutation) CreatePivoted<T>(
        in ReadOnlyTensorSpan<T> matrix, double relativeTolerance, Triangle? triangle,
        CancellationToken cancellationToken) where T : struct, INumberBase<T>
    {
        if (!double.IsFinite(relativeTolerance) || relativeTolerance < 0 || relativeTolerance >= 1)
        {
            throw new ArgumentOutOfRangeException(nameof(relativeTolerance));
        }

        if (triangle is Triangle named)
        {
            DenseMatrix.CheckTriangle(named);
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
        var isValid = TryCopy(matrix, n, triangle, values, cancellationToken)
            && (triangle is not null || IsSymmetric(values, n, cancellationToken));
        var norm = isValid ? ConditionEstimate.Norm(values, n) : default;
        var scales = isValid ? ChooseScales(original, n, 1) : null;
        if (scales is not null)
        {
            ScaleMatrix(values, n, scales, cancellationToken);
            CopyDiagonal(values, original, residuals);
        }

        var permutation = DenseMatrix.IdentityPermutation(n);
        if (!TryFactorPivoted(matrix, relativeTolerance, triangle, isValid, values, original, residuals, scales,
            permutation, cancellationToken))
        {
            // The matrix is not positive definite. Without scales the entry that overflowed can be finite, and another
            // fault is then found later. Report the one that is found without them.
            if (scales is not null && TryCopy(matrix, n, triangle, values, cancellationToken))
            {
                CopyDiagonal(values, original, residuals);
                TryFactorPivoted(matrix, relativeTolerance, triangle, isValid, values, original, residuals,
                    scales: null, permutation, cancellationToken);
            }

            ThrowNotPositiveDefinite();
        }

        if (scales is not null)
        {
            RestoreFactor(values, n, scales, cancellationToken);
        }

        return (new CholeskyFactorization(values, n, norm), permutation);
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
    private static bool TryFactorPivoted<T>(in ReadOnlyTensorSpan<T> matrix, double relativeTolerance,
        Triangle? triangle, bool isValid, double[] values, Span<double> original, Span<double> residuals,
        double[]? scales, int[] permutation, CancellationToken cancellationToken) where T : struct, INumberBase<T>
    {
        var n = permutation.Length;
        // Without vectors the blocks cost more than they save.
        var width = isValid && Vector128.IsHardwareAccelerated ? PivotedBlockWidth : n;
        var start = 0;
        var end = Math.Min(n, width + n % TrailingBlock.ColumnMultiple);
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
                    ReadColumn(matrix, permutation.AsSpan(i + 1), permutation[i], triangle,
                        values.AsSpan(i * n + i + 1));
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

            TrailingBlock.Subtract(values, n, start, end, n, toDiagonal: true, cancellationToken);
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
    private static bool TryCopy<T>(in ReadOnlyTensorSpan<T> matrix, int n, Triangle? triangle, double[] values,
        CancellationToken cancellationToken) where T : struct, INumberBase<T>
    {
        const int MostRows = 32;
        for (var start = 0; start < n; start += MostRows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rows = Math.Min(MostRows, n - start);
            try
            {
                if (triangle is Triangle source)
                {
                    DenseMatrix.CopyTriangleRows(matrix, n, source, start, start + rows, values);
                }
                else if (rows == n)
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

        if (triangle is Triangle copied)
        {
            DenseMatrix.CopyMirrorImage(values, n, copied);
        }

        return true;
    }

    // Reads the given rows of a column from one triangle, or from both to check that they agree.
    private static void ReadColumn<T>(in ReadOnlyTensorSpan<T> matrix, ReadOnlySpan<int> rows, int column,
        Triangle? triangle, Span<double> entries) where T : struct, INumberBase<T>
    {
        for (var i = 0; i < rows.Length; i++)
        {
            if (triangle is Triangle source)
            {
                var isStored = rows[i] > column == (source == Triangle.Lower);
                entries[i] = DenseMatrix.Read(isStored ? matrix[rows[i], column] : matrix[column, rows[i]],
                    nameof(matrix));
                continue;
            }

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
}
