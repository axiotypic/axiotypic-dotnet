// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Diagnostics;
using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics.LinearAlgebra;

/// <summary>Forward and backward substitution for real triangular systems.</summary>
public static partial class Triangular
{
    /// <summary>
    /// Solves a triangular system with a single right-hand side. Only the selected triangle is read.
    /// A unit diagonal is assumed to consist entirely of ones and is never read.
    /// </summary>
    /// <remarks>
    /// For an n by n matrix, supply n finite right-hand side entries and space for at least n results. The solution
    /// may overwrite the right-hand side. Its output elements must not overlap the matrix.
    /// Set <paramref name="transpose"/> to solve with the transpose of the selected triangle.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The matrix is empty or not square, the vector lengths or overlap
    /// are invalid, or a required entry is not real and finite.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="triangle"/> is not a named value.</exception>
    /// <exception cref="InvalidOperationException">A required diagonal entry is zero.</exception>
    /// <exception cref="OverflowException">An entry of the solution exceeds the range of double precision.</exception>
    public static void Solve<T>(in ReadOnlyTensorSpan<T> matrix, ReadOnlySpan<double> rightHandSide,
        Span<double> destination, Triangle triangle, bool transpose = false, bool unitDiagonal = false)
        where T : struct, INumberBase<T>
    {
        DenseMatrix.CheckTriangle(triangle);
        var (n, _) = DenseMatrix.Shape(matrix, square: true);
        DenseMatrix.CheckVectors(rightHandSide, n, destination, n);
        GuardMatrix.EnsureNoOverlap(matrix, destination[..n]);
        rightHandSide.CopyTo(destination);
        Substitute(matrix, destination[..n], triangle, transpose, unitDiagonal);
    }

    /// <summary>Solves a triangular system with one right-hand side per column of B.</summary>
    /// <remarks>
    /// For an n by n matrix supply two n by k matrices for B and the solution. They may coincide
    /// exactly for an in-place solve. Otherwise their elements must not overlap. The destination must
    /// be disjoint from the coefficient matrix. Only the selected triangle is read. The diagonal
    /// is never read when <paramref name="unitDiagonal"/> is true. Transposition applies to the selected triangle.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The coefficient matrix is empty or not square, the shapes or overlap
    /// are invalid, or a required entry is not real and finite.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="triangle"/> is not a named value.</exception>
    /// <exception cref="InvalidOperationException">A required diagonal entry is zero.</exception>
    /// <exception cref="OverflowException">An entry of the solution exceeds the range of double precision.</exception>
    public static void SolveMany<T>(in ReadOnlyTensorSpan<T> matrix, in ReadOnlyTensorSpan<double> rightHandSide,
        in TensorSpan<double> destination, Triangle triangle, bool transpose = false, bool unitDiagonal = false)
        where T : struct, INumberBase<T>
    {
        DenseMatrix.CheckTriangle(triangle);
        _ = DenseMatrix.Shape(matrix, square: true);
        SolveBatch(matrix, rightHandSide, destination, triangle, transpose, unitDiagonal);
    }

    internal static void Substitute<T>(ReadOnlyTensorSpan<T> matrix, Span<double> x, Triangle triangle,
        bool transpose = false, bool unitDiagonal = false) where T : struct, INumberBase<T>
    {
        if (typeof(T) == typeof(double) && transpose && x.Length >= ShortRow
            && matrix.TryGetSpan([0, 0], x.Length, out _))
        {
            SubstituteByRows(matrix, x, triangle, unitDiagonal);
        }
        else
        {
            SubstituteByEquations(matrix, x, triangle, transpose, unitDiagonal, useDot: true, out _);
        }
    }

    // Accumulate in the same order as a column of a batch of projections.
    internal static void SubstituteLower(ReadOnlyTensorSpan<double> lower, Span<double> x, out bool underflowed)
        => SubstituteByEquations(lower, x, Triangle.Lower, transpose: false, unitDiagonal: false,
            useDot: false, out underflowed);

    // Cholesky stores both triangles of its factor. LU stores L with an implicit unit diagonal and U.
    internal static int[]? SolveFactored<T>(ReadOnlyTensorSpan<T> factor, Span<double> x,
        bool unitLower = false, bool useDot = true, bool keepScale = false) where T : struct, INumberBase<T>
    {
        var exponents = SubstituteByEquations(factor, x, Triangle.Lower, transpose: false, unitDiagonal: unitLower,
            useDot, out _, Scaling.Keep);
        return SubstituteByEquations(factor, x, Triangle.Upper, transpose: false, unitDiagonal: false,
            useDot, out _, keepScale ? Scaling.Keep : Scaling.Restore, exponents);
    }

    // QR stores Rᵀ as a lower triangle. Restore the scale only after every dependent row has been solved.
    internal static void SubstituteScaledTranspose(ReadOnlyTensorSpan<double> factor, Span<double> x, int[] exponents)
    {
        _ = SubstituteByEquations(factor, x, Triangle.Lower, transpose: true, unitDiagonal: false, useDot: false,
            out _, Scaling.Restore, exponents);
    }

    private enum Scaling
    {
        None,
        Keep,
        Restore,
    }

    private static int[]? SubstituteByEquations<T>(in ReadOnlyTensorSpan<T> matrix, Span<double> x, Triangle triangle,
        bool transpose, bool unitDiagonal, bool useDot, out bool underflowed,
        Scaling scaling = Scaling.None, int[]? exponents = null)
        where T : struct, INumberBase<T>
    {
        underflowed = false;
        double[]? subnormals = null;
        var forward = (triangle == Triangle.Lower) != transpose;
        var hasNonzeroComponent = false;
        for (var k = 0; k < x.Length; k++)
        {
            var i = forward ? k : x.Length - k - 1;
            var sum = x[i];
            var start = forward ? 0 : i + 1;
            var end = forward ? i : x.Length;
            if (TryReadRow(matrix, i, start, end, transpose, out var entries) && exponents is null)
            {
                if (useDot)
                {
                    sum -= PinnedPrimitives.Dot(entries, x[start..end]);
                }
                else
                {
                    for (var j = start; j < end; j++)
                    {
                        sum = Math.FusedMultiplyAdd(-entries[j - start], x[j], sum);
                    }
                }
            }
            else if (exponents is null)
            {
                for (var j = start; j < end; j++)
                {
                    var entry = transpose ? matrix[j, i] : matrix[i, j];
                    sum = Math.FusedMultiplyAdd(-DenseMatrix.Read(entry, nameof(matrix)), x[j], sum);
                }
            }

            var diagonal = ReadDiagonal(matrix, i, unitDiagonal);
            var result = sum / diagonal;
            if (exponents is not null || NeedsExactRow(hasNonzeroComponent, sum, result))
            {
                var exact = SumExtremeRow(matrix, entries, x, i, start, end, transpose, 1, exponents);
                if (scaling != Scaling.None)
                {
                    // Once a component needs a wider exponent, carry its scale through
                    // every dependent row, including the upper solve.
                    var (value, exponent) = exact.GetNormalizedSum(diagonal);
                    if (exponents is not null || exponent is < -1022 or > 1023)
                    {
                        exponents ??= new int[x.Length];
                        exponents[i] = exponent;
                        result = value;
                        if (scaling == Scaling.Restore && exponent < -1022)
                        {
                            // Later rows need all 53 bits. For the final output, round the exact quotient directly
                            // to a subnormal. Rounding it to 53 bits first can move it onto a midpoint.
                            subnormals ??= new double[x.Length];
                            subnormals[i] = exact.GetSum(diagonal);
                        }
                    }
                    else
                    {
                        result = Math.ScaleB(value, exponent);
                    }
                }
                else
                {
                    result = DivideExactRow(exact, diagonal, out var lostRange);
                    underflowed |= lostRange;
                }
            }

            x[i] = DenseMatrix.CheckResult(result);
            hasNonzeroComponent |= result != 0;
        }

        if (scaling == Scaling.Restore && exponents is not null)
        {
            for (var i = 0; i < x.Length; i++)
            {
                x[i] = exponents[i] < -1022 ? subnormals![i]
                    : DenseMatrix.CheckResult(Math.ScaleB(x[i], exponents[i]));
            }

            return null;
        }

        return exponents;
    }

    // Solves with the transpose of a triangle of rows of adjacent doubles. Row i of the stored triangle holds
    // the coefficients of component i in the other equations, so once component i is solved its fused
    // products leave all of their numerators at once, reading the row as a span. Each numerator takes its
    // products in the order the components are solved, which reverses the order of SubstituteByEquations
    // in a backward solve.
    private static void SubstituteByRows<T>(in ReadOnlyTensorSpan<T> matrix, Span<double> x, Triangle triangle,
        bool unitDiagonal) where T : struct, INumberBase<T>
    {
        var n = x.Length;
        var forward = triangle == Triangle.Upper;
        // Dense storage is one span with row i at i × width. Other storage is read a row at a time.
        var width = (int)matrix.Lengths[1];
        ReadOnlySpan<T> all = default;
        var dense = matrix.IsDense && matrix.TryGetSpan([0, 0], checked((int)matrix.FlattenedLength), out all);
        double[]? rented = null;
        // x keeps the right-hand side of each unsolved equation for SumExtremeRow.
        var numerators = n <= 256 ? stackalloc double[n] : (rented = ArrayPool<double>.Shared.Rent(n)).AsSpan(0, n);
        try
        {
            x.CopyTo(numerators);
            var hasNonzeroComponent = false;
            for (var k = 0; k < n; k++)
            {
                var i = forward ? k : n - k - 1;
                var sum = numerators[i];
                if (!double.IsFinite(sum))
                {
                    // An entry that is not finite leaves the numerator NaN or infinite, as overflowing terms
                    // can. Read the entries as SubstituteByEquations does, so that the same error comes first.
                    for (var j = forward ? 0 : i + 1; j < (forward ? i : n); j++)
                    {
                        _ = DenseMatrix.Read(matrix[j, i], nameof(matrix));
                    }
                }

                var diagonal = ReadDiagonal(matrix, i, unitDiagonal);
                var result = sum / diagonal;
                if (NeedsExactRow(hasNonzeroComponent, sum, result))
                {
                    result = SumExtremeRow(matrix, [], x, i, forward ? 0 : i + 1, forward ? i : n,
                        transpose: true, 1).GetSum(diagonal);
                }

                x[i] = DenseMatrix.CheckResult(result);
                hasNonzeroComponent |= result != 0;

                var start = forward ? i + 1 : 0;
                var length = forward ? n - start : i;
                if (length == 0)
                {
                    continue;
                }

                ReadOnlySpan<T> row;
                if (dense)
                {
                    row = all.Slice(i * width + start, length);
                }
                else if (!matrix.TryGetSpan([i, start], length, out row))
                {
                    throw new UnreachableException("Every row of the matrix holds adjacent entries.");
                }

                var entries = SpanViews.As<T, double>(row);
                var remaining = numerators.Slice(start, length);
                var component = -x[i];
                if (length < ShortRow || !CompensatedLanes.IsHardwareAccelerated)
                {
                    // A call costs more than a few products, and emulated vector products cost more than these.
                    for (var j = 0; j < length; j++)
                    {
                        remaining[j] = Math.FusedMultiplyAdd(entries[j], component, remaining[j]);
                    }
                }
                else
                {
                    PinnedPrimitives.FusedMultiplyAdd(entries, component, remaining, remaining);
                }
            }
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<double>.Shared.Return(rented);
            }
        }
    }

    private const int ShortRow = 8;

    // The stored factors and most callers have rows of adjacent doubles.
    private static bool TryReadRow<T>(ReadOnlyTensorSpan<T> matrix, int i, int start, int end, bool transpose,
        out ReadOnlySpan<double> entries) where T : struct
    {
        if (typeof(T) != typeof(double) || transpose || start >= end
            || !matrix.TryGetSpan([i, start], end - start, out var row))
        {
            entries = default;
            return false;
        }

        entries = SpanViews.As<T, double>(row);
        DenseMatrix.CheckEntries(entries, nameof(matrix));
        return true;
    }

    // Uses the row that TryReadRow found. It is empty if the entries are not adjacent doubles.
    private static double ReadEntry<T>(in ReadOnlyTensorSpan<T> matrix, ReadOnlySpan<double> row, int i, int j,
        int start, bool transpose) where T : struct, INumberBase<T> =>
        !row.IsEmpty ? row[j - start] : DenseMatrix.Read(transpose ? matrix[j, i] : matrix[i, j], nameof(matrix));

    private static double ReadDiagonal<T>(in ReadOnlyTensorSpan<T> matrix, int i, bool unitDiagonal)
        where T : struct, INumberBase<T>
    {
        var diagonal = unitDiagonal ? 1 : DenseMatrix.Read(matrix[i, i], nameof(matrix));
        return diagonal != 0 ? diagonal : throw new InvalidOperationException("The triangular matrix is singular.");
    }

    // When all solved components are zero the numerator is exactly the RHS.
    // Otherwise cancellation or division by a large diagonal can lose significant bits.
    private static bool NeedsExactRow(bool nonzero, double sum, double result) =>
        (nonzero && !double.IsNormal(sum)) || (sum != 0 && !double.IsNormal(result));

    private static double DivideExactRow(in ExactProductSum sum, double diagonal, out bool underflowed)
    {
        var result = sum.GetSum(diagonal);
        // An exactly zero numerator did not lose range in the subtraction or division.
        underflowed = !double.IsNormal(result) && sum.Sign != 0;
        return result;
    }

    private static ExactProductSum SumExtremeRow<T>(ReadOnlyTensorSpan<T> matrix, ReadOnlySpan<double> entries,
        ReadOnlySpan<double> x, int i, int start, int end, bool transpose, int stride, int[]? exponents = null)
        where T : struct, INumberBase<T>
    {
        // No single row scale can retain a tiny product alongside two overflowing
        // terms that cancel. Round only after the division by the diagonal.
        var sum = new ExactProductSum();
        sum.AddProduct(x[i * stride], 1, exponents?[i] ?? 0);
        for (var j = start; j < end; j++)
        {
            if (x[j * stride] == 0)
            {
                continue;
            }

            var entry = ReadEntry(matrix, entries, i, j, start, transpose);
            sum.AddProduct(-entry, x[j * stride], exponents?[j] ?? 0);
        }

        return sum;
    }
}
