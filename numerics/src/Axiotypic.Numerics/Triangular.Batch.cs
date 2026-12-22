// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public static partial class Triangular
{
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
                var flags = underflowed.IsEmpty ? default : underflowed.Slice(first, width);
                SubstitutePanel(matrix, panel, width, triangle, transpose, unitDiagonal, flags);
                if (solveUpper)
                {
                    SubstitutePanel(matrix, panel, width, Triangle.Upper);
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
                for (var j = start; j < end; j++)
                {
                    TensorPrimitives.FusedMultiplyAdd(panel.Slice(j * width, width), -entries[j - start], sums, sums);
                }
            }
            else
            {
                for (var j = start; j < end; j++)
                {
                    var entry = DenseMatrix.Read(transpose ? matrix[j, i] : matrix[i, j], nameof(matrix));
                    TensorPrimitives.FusedMultiplyAdd(panel.Slice(j * width, width), -entry, sums, sums);
                }
            }

            var diagonal = unitDiagonal ? 1 : DenseMatrix.Read(matrix[i, i], nameof(matrix));
            if (diagonal == 0)
            {
                throw new InvalidOperationException("The triangular matrix is singular.");
            }

            // Keep the original right-hand side in the panel until this row has been solved.
            // Each column independently reuses the exact recovery path of the vector solve.
            for (var j = 0; j < width; j++)
            {
                var result = sums[j] / diagonal;
                if (NeedsExactRow(nonzero[j], sums[j], result))
                {
                    var exact = SumExtremeRow(matrix, panel[j..], i, start, end, transpose, width);
                    result = DivideExactRow(exact, diagonal, out var lostRange);
                    if (!underflowed.IsEmpty)
                    {
                        underflowed[j] |= lostRange;
                    }
                }

                row[j] = DenseMatrix.CheckResult(result);
                nonzero[j] |= result != 0;
            }
        }
    }
}
