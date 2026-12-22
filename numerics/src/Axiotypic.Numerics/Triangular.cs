// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using static Axiotypic.Numerics.ExactDouble;

namespace Axiotypic.Numerics;

/// <summary>The part of a square matrix used in a triangular solve, before any transposition.</summary>
public enum Triangle
{
    /// <summary>Use entries on and below the diagonal.</summary>
    Lower,
    /// <summary>Use entries on and above the diagonal.</summary>
    Upper,
}

/// <summary>Forward and backward substitution for real triangular systems.</summary>
public static class Triangular
{
    /// <summary>
    /// Solves a triangular system with a single right-hand side. Only the selected triangle is read.
    /// A unit diagonal is assumed to consist entirely of ones and is never read.
    /// </summary>
    /// <remarks>
    /// The solution may overwrite the right-hand side. Its output elements must not overlap the matrix.
    /// Use transpose to solve with the transpose of the selected triangle.
    /// </remarks>
    /// <exception cref="InvalidOperationException">A required diagonal entry is zero.</exception>
    public static void Solve<T>(in ReadOnlyTensorSpan<T> matrix, ReadOnlySpan<double> rightHandSide,
        Span<double> destination, Triangle triangle, bool transpose = false, bool unitDiagonal = false)
        where T : struct, INumberBase<T>
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)triangle, (uint)Triangle.Upper, nameof(triangle));
        var (n, _) = DenseMatrix.Shape(matrix, square: true);
        DenseMatrix.CheckVectors(rightHandSide, n, destination, n);
        GuardMatrix.EnsureNoOverlap(matrix, destination[..n]);
        rightHandSide.CopyTo(destination);
        Substitute(matrix, destination[..n], triangle, transpose, unitDiagonal);
    }

    internal static void Substitute<T>(ReadOnlyTensorSpan<T> matrix, Span<double> x, Triangle triangle,
        bool transpose = false, bool unitDiagonal = false) where T : struct, INumberBase<T>
    {
        var forward = (triangle == Triangle.Lower) != transpose;
        var hasNonzeroComponent = false;
        for (var k = 0; k < x.Length; k++)
        {
            var i = forward ? k : x.Length - k - 1;
            var sum = x[i];
            var start = forward ? 0 : i + 1;
            var end = forward ? i : x.Length;
            // The stored factors and most callers have rows of adjacent doubles.
            if (typeof(T) == typeof(double) && !transpose && start < end
                && matrix.TryGetSpan([i, start], end - start, out var row))
            {
                ReadOnlySpan<double> entries;
                // SAFETY: T is double here.
                unsafe
                {
                    entries = MemoryMarshal.Cast<T, double>(row);
                }

                if (!TensorPrimitives.IsFiniteAll(entries))
                {
                    throw new NumericsArgumentException("All entries must be finite.", nameof(matrix));
                }

                sum -= TensorPrimitives.Dot(entries, x[start..end]);
            }
            else
            {
                for (var j = start; j < end; j++)
                {
                    var entry = transpose ? matrix[j, i] : matrix[i, j];
                    sum = Math.FusedMultiplyAdd(-DenseMatrix.Read(entry, nameof(matrix)), x[j], sum);
                }
            }

            var diagonal = unitDiagonal ? 1 : DenseMatrix.Read(matrix[i, i], nameof(matrix));
            if (diagonal == 0)
            {
                throw new InvalidOperationException("The triangular matrix is singular.");
            }

            // When all solved components are zero the numerator is exactly the RHS.
            // Otherwise a zero or subnormal sum may have lost significant product bits.
            var result = hasNonzeroComponent && !double.IsNormal(sum)
                ? SolveExtremeRow(matrix, x, i, start, end, transpose, diagonal)
                : sum / diagonal;
            x[i] = DenseMatrix.CheckResult(result);
            hasNonzeroComponent |= result != 0;
        }
    }

    private static double SolveExtremeRow<T>(ReadOnlyTensorSpan<T> matrix, ReadOnlySpan<double> x,
        int i, int start, int end, bool transpose, double diagonal) where T : struct, INumberBase<T>
    {
        // No single row scale can retain a tiny product alongside two overflowing
        // terms that cancel. Accumulate exactly in units of double.Epsilon squared.
        var numerator = InSubnormalUnits(x[i]) << -SubnormalExponent;
        for (var j = start; j < end; j++)
        {
            if (x[j] == 0)
            {
                continue;
            }

            var entry = DenseMatrix.Read(transpose ? matrix[j, i] : matrix[i, j], nameof(matrix));
            if (entry != 0)
            {
                numerator -= InSubnormalUnits(entry) * InSubnormalUnits(x[j]);
            }
        }

        return DivideInSubnormalUnits(numerator, InSubnormalUnits(diagonal));
    }
}
