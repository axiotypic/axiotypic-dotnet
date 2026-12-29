// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics.LinearAlgebra;

public static partial class Triangular
{
    // The fewest solved rows for which it is faster to go through them once for each strip of columns.
    private const int MinStripRows = 4;

    // The number of vectors in a strip. That is enough to start as many operations at a time as common processors
    // allow, and they fit in 16 registers with their factors.
    private const int StripVectors = 8;

    // LU and Cholesky store the two factors in the same square buffer.
    // Apply both to each panel while it is still in contiguous storage.
    internal static void SolveBatch<T>(ReadOnlyTensorSpan<T> matrix, ReadOnlyTensorSpan<double> rightHandSide,
        TensorSpan<double> destination, Triangle triangle, bool transpose = false, bool unitDiagonal = false,
        bool solveUpper = false, ReadOnlySpan<int> permutation = default, Span<bool> underflowed = default)
        where T : struct, INumberBase<T>
    {
        var order = checked((int)matrix.Lengths[0]);
        var count = SolvePanels.Validate(rightHandSide, destination, order, order);
        MatrixOutput.Disjoint(matrix, destination);
        if (count == 0)
        {
            return;
        }

        var size = checked(order * Math.Min(count, SolvePanels.MaxWidth));
        var buffer = ArrayPool<double>.Shared.Rent(size);
        try
        {
            for (var first = 0; first < count;)
            {
                var width = Math.Min(count - first, SolvePanels.MaxWidth);
                var panel = buffer.AsSpan(0, order * width);
                SolvePanels.Read(rightHandSide, panel, first, width, permutation);
                if (solveUpper)
                {
                    SolveFactoredPanel(matrix, panel, width, first, unitDiagonal, rightHandSide, permutation);
                }
                else
                {
                    var flags = underflowed.IsEmpty ? default : underflowed.Slice(first, width);
                    SubstitutePanel(matrix, panel, width, triangle, transpose, unitDiagonal, flags);
                }

                SolvePanels.Write(panel, destination, first, width);
                first += width;
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(buffer);
        }
    }

    // Solve for consecutive columns of the identity. The first rows of the lower solve are known zeros.
    internal static void InvertPanel(ReadOnlyTensorSpan<double> factors, Span<double> panel, int width, int first,
        bool unitLower)
    {
        panel.Clear();
        for (var j = 0; j < width; j++)
        {
            panel[(first + j) * width + j] = 1;
        }

        SolveFactoredPanel(factors, panel, width, first, unitLower, default, default);
    }

    // An empty right-hand side stands for the identity. Otherwise its columns remain available for a retry,
    // even in an in-place solve, until SolveBatch writes the whole panel back.
    private static void SolveFactoredPanel<T>(in ReadOnlyTensorSpan<T> factors, Span<double> panel, int width,
        int first, bool unitLower, in ReadOnlyTensorSpan<double> rightHandSide, ReadOnlySpan<int> permutation)
        where T : struct, INumberBase<T>
    {
        Span<bool> lower = stackalloc bool[width];
        Span<bool> upper = stackalloc bool[width];
        try
        {
            var skip = rightHandSide.IsEmpty ? first : 0;
            SubstitutePanel(skip == 0 ? factors : factors[skip.., skip..], panel[(skip * width)..], width,
                Triangle.Lower, unitDiagonal: unitLower, underflowed: lower);
            SubstitutePanel(factors, panel, width, Triangle.Upper, underflowed: upper);
        }
        catch (OverflowException)
        {
            // An intermediate can overflow even when the solution is bounded. The interrupted panel is
            // incomplete, so repeat all its columns and check the range of the final entries below.
            lower.Fill(true);
            upper.Clear();
        }

        // A tiny component can become significant again after division by a small pivot. Repeat the
        // affected columns, keeping a separate exponent until the last equation has been solved.
        var order = panel.Length / width;
        for (var j = 0; j < width; j++)
        {
            if (!lower[j] && !upper[j])
            {
                continue;
            }

            using var buffer = new PooledBuffer<double>(order);
            var column = buffer.Values;
            if (rightHandSide.IsEmpty)
            {
                column.Clear();
                column[first + j] = 1;
            }
            else
            {
                SolvePanels.Read(rightHandSide, column, first + j, 1, permutation);
            }

            SolveFactored(factors, column, unitLower, useDot: false);
            for (var i = 0; i < order; i++)
            {
                panel[i * width + j] = column[i];
            }
        }
    }

    internal static void SubstitutePanel<T>(ReadOnlyTensorSpan<T> matrix, Span<double> panel, int width,
        Triangle triangle, bool transpose = false, bool unitDiagonal = false, Span<bool> underflowed = default)
        where T : struct, INumberBase<T>
    {
        if (width == 1)
        {
            // Match the summation order of wider panels, including a one-column tail.
            SubstituteByEquations(matrix, panel, triangle, transpose, unitDiagonal, useDot: false, out var lostRange);
            if (!underflowed.IsEmpty)
            {
                underflowed[0] = lostRange;
            }

            return;
        }

        var order = panel.Length / width;
        var forward = (triangle == Triangle.Lower) != transpose;
        Span<double> sums = stackalloc double[width];
        Span<bool> nonzero = stackalloc bool[width];
        Span<double> factors = stackalloc double[width];
        nonzero.Clear();
        underflowed.Clear();
        for (var k = 0; k < order; k++)
        {
            var i = forward ? k : order - 1 - k;
            var row = panel.Slice(i * width, width);
            row.CopyTo(sums);
            var start = forward ? 0 : i + 1;
            var end = forward ? i : order;
            if (TryReadRow(matrix, i, start, end, transpose, out var entries))
            {
                SubtractRows(panel[(start * width)..], entries, sums);
            }
            else
            {
                for (var j = start; j < end; j++)
                {
                    var entry = DenseMatrix.Read(transpose ? matrix[j, i] : matrix[i, j], nameof(matrix));
                    PinnedPrimitives.FusedMultiplyAdd(panel.Slice(j * width, width), -entry, sums, sums);
                }
            }

            var diagonal = ReadDiagonal(matrix, i, unitDiagonal);

            // Keep the original right-hand side in the panel until this row has been solved.
            // Each column independently reuses the exact recovery path of the vector solve.
            var hasFactors = false;
            for (var j = 0; j < width; j++)
            {
                var result = sums[j] / diagonal;
                if (NeedsExactRow(nonzero[j], sums[j], result))
                {
                    if (sums[j] == 0 && !hasFactors)
                    {
                        CombineFactors(matrix, panel, i, start, end, transpose, entries, factors);
                        hasFactors = true;
                    }

                    if (sums[j] == 0 && factors[j] == 0)
                    {
                        // Every product has a zero factor, which is usual in a sparse matrix, so the sum is exact.
                        // Recovery would also give a positive zero, whatever the sign of the diagonal.
                        result = 0;
                    }
                    else
                    {
                        var exact = SumExtremeRow(matrix, entries, panel[j..], i, start, end, transpose, width);
                        result = DivideExactRow(exact, diagonal, out var lostRange);
                        if (!underflowed.IsEmpty)
                        {
                            underflowed[j] |= lostRange;
                        }
                    }
                }

                row[j] = DenseMatrix.CheckResult(result);
                nonzero[j] |= result != 0;
            }
        }
    }

    // Combines the bits of the components that nonzero entries multiply, for each column. The result is zero only if
    // all of them are. A sum of the products could also underflow or cancel.
    private static void CombineFactors<T>(ReadOnlyTensorSpan<T> matrix, ReadOnlySpan<double> panel, int i, int start,
        int end, bool transpose, ReadOnlySpan<double> entries, Span<double> factors) where T : struct, INumberBase<T>
    {
        factors.Clear();
        for (var j = start; j < end; j++)
        {
            if (ReadEntry(matrix, entries, i, j, start, transpose) != 0)
            {
                PinnedPrimitives.BitwiseOr(panel.Slice(j * factors.Length, factors.Length), factors, factors);
            }
        }
    }

    // Subtracts from the sums the product of each entry and its row of the panel. Every column takes its products in
    // the order of the rows, with one rounding each, so its sum is the same whichever way it is computed.
    private static void SubtractRows(ReadOnlySpan<double> rows, ReadOnlySpan<double> entries, Span<double> sums)
    {
        var width = sums.Length;
        if (entries.Length < MinStripRows || !CompensatedLanes.IsHardwareAccelerated)
        {
            for (var j = 0; j < entries.Length; j++)
            {
                PinnedPrimitives.FusedMultiplyAdd(rows.Slice(j * width, width), -entries[j], sums, sums);
            }

            return;
        }

        // The sums of a strip stay in registers while all of the rows pass.
        var column = 0;
        for (; column <= width - StripVectors * Vector<double>.Count; column += StripVectors * Vector<double>.Count)
        {
            SubtractStrip(rows[column..], width, entries, sums[column..]);
        }

        // Sixteen right-hand sides fill only half a strip with 256-bit vectors. Keep their sums together too.
        if (column <= width - 4 * Vector<double>.Count)
        {
            SubtractFourVectors(rows[column..], width, entries, sums[column..]);
            column += 4 * Vector<double>.Count;
        }

        for (; column <= width - Vector<double>.Count; column += Vector<double>.Count)
        {
            var sum = new Vector<double>(sums[column..]);
            for (var j = 0; j < entries.Length; j++)
            {
                sum = Vector.FusedMultiplyAdd(new Vector<double>(rows[(j * width + column)..]),
                    new Vector<double>(-entries[j]), sum);
            }

            sum.CopyTo(sums[column..]);
        }

        for (; column < width; column++)
        {
            var sum = sums[column];
            for (var j = 0; j < entries.Length; j++)
            {
                sum = Math.FusedMultiplyAdd(rows[j * width + column], -entries[j], sum);
            }

            sums[column] = sum;
        }
    }

    private static void SubtractFourVectors(ReadOnlySpan<double> rows, int width, ReadOnlySpan<double> entries,
        Span<double> sums)
    {
        var count = Vector<double>.Count;
        sums = sums[..(4 * count)];
        var sum0 = new Vector<double>(sums);
        var sum1 = new Vector<double>(sums[count..]);
        var sum2 = new Vector<double>(sums[(2 * count)..]);
        var sum3 = new Vector<double>(sums[(3 * count)..]);
        for (var j = 0; j < entries.Length; j++)
        {
            var row = rows.Slice(j * width, 4 * count);
            var factor = new Vector<double>(-entries[j]);
            sum0 = Vector.FusedMultiplyAdd(new Vector<double>(row), factor, sum0);
            sum1 = Vector.FusedMultiplyAdd(new Vector<double>(row[count..]), factor, sum1);
            sum2 = Vector.FusedMultiplyAdd(new Vector<double>(row[(2 * count)..]), factor, sum2);
            sum3 = Vector.FusedMultiplyAdd(new Vector<double>(row[(3 * count)..]), factor, sum3);
        }

        sum0.CopyTo(sums);
        sum1.CopyTo(sums[count..]);
        sum2.CopyTo(sums[(2 * count)..]);
        sum3.CopyTo(sums[(3 * count)..]);
    }

    private static void SubtractStrip(ReadOnlySpan<double> rows, int width, ReadOnlySpan<double> entries,
        Span<double> sums)
    {
        var count = Vector<double>.Count;
        sums = sums[..(StripVectors * count)];
        var sum0 = new Vector<double>(sums);
        var sum1 = new Vector<double>(sums[count..]);
        var sum2 = new Vector<double>(sums[(2 * count)..]);
        var sum3 = new Vector<double>(sums[(3 * count)..]);
        var sum4 = new Vector<double>(sums[(4 * count)..]);
        var sum5 = new Vector<double>(sums[(5 * count)..]);
        var sum6 = new Vector<double>(sums[(6 * count)..]);
        var sum7 = new Vector<double>(sums[(7 * count)..]);
        for (var j = 0; j < entries.Length; j++)
        {
            var row = rows.Slice(j * width, StripVectors * count);
            var factor = new Vector<double>(-entries[j]);
            sum0 = Vector.FusedMultiplyAdd(new Vector<double>(row), factor, sum0);
            sum1 = Vector.FusedMultiplyAdd(new Vector<double>(row[count..]), factor, sum1);
            sum2 = Vector.FusedMultiplyAdd(new Vector<double>(row[(2 * count)..]), factor, sum2);
            sum3 = Vector.FusedMultiplyAdd(new Vector<double>(row[(3 * count)..]), factor, sum3);
            sum4 = Vector.FusedMultiplyAdd(new Vector<double>(row[(4 * count)..]), factor, sum4);
            sum5 = Vector.FusedMultiplyAdd(new Vector<double>(row[(5 * count)..]), factor, sum5);
            sum6 = Vector.FusedMultiplyAdd(new Vector<double>(row[(6 * count)..]), factor, sum6);
            sum7 = Vector.FusedMultiplyAdd(new Vector<double>(row[(7 * count)..]), factor, sum7);
        }

        sum0.CopyTo(sums);
        sum1.CopyTo(sums[count..]);
        sum2.CopyTo(sums[(2 * count)..]);
        sum3.CopyTo(sums[(3 * count)..]);
        sum4.CopyTo(sums[(4 * count)..]);
        sum5.CopyTo(sums[(5 * count)..]);
        sum6.CopyTo(sums[(6 * count)..]);
        sum7.CopyTo(sums[(7 * count)..]);
    }
}
