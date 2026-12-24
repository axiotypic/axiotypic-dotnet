// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

/// <summary>
/// Real Cholesky factorization A = L Lᵀ of a symmetric positive definite matrix.
/// The factorization owns its storage.
/// </summary>
public sealed partial class CholeskyFactorization
{
    // L with its mirror image above the diagonal, so that both triangular solves read along rows.
    private readonly double[] _factor;

    private CholeskyFactorization(int order)
    {
        Order = order;
        _factor = new double[checked(order * order)];
    }

    private CholeskyFactorization(double[] matrix, int order)
    {
        Order = order;
        _factor = matrix;
        if (order >= MinBlockedOrder && Vector.IsHardwareAccelerated && !HasTinyDiagonal(matrix, order) &&
            IsSymmetric(matrix, order))
        {
            FactorInBlocks(matrix, order);
        }
        else
        {
            // This also reports the first fault of a matrix that is not symmetric.
            FactorRows(matrix, order, 0, order, checkSymmetry: true);
        }
    }

    // Factors the diagonal block of the given rows. The products of the columns before it are already subtracted.
    private static void FactorRows(double[] matrix, int order, int start, int count, bool checkSymmetry)
    {
        for (var i = start; i < start + count; i++)
        {
            for (var j = start; j <= i; j++)
            {
                var index = i * order + j;
                var sum = matrix[index];
                if (checkSymmetry && sum != matrix[j * order + i])
                {
                    throw new NumericsArgumentException("The matrix must be symmetric.", nameof(matrix));
                }

                // A vectorized product has a fixed cost that short rows do not repay.
                var x = matrix.AsSpan(i * order + start, j - start);
                var y = matrix.AsSpan(j * order + start, j - start);
                if (x.Length < 32)
                {
                    for (var k = 0; k < x.Length; k++)
                    {
                        sum = Math.FusedMultiplyAdd(-x[k], y[k], sum);
                    }
                }
                else
                {
                    sum -= TensorPrimitives.Dot<double>(x, y);
                }

                if (i == j)
                {
                    // The sum can be NaN if an earlier block has an entry that is not finite.
                    if (!(sum > 0))
                    {
                        ThrowNotPositiveDefinite();
                    }

                    matrix[index] = Math.Sqrt(sum);
                }
                else
                {
                    matrix[index] = matrix[j * order + i] = CheckEntry(sum / matrix[j * order + j]);
                }
            }
        }
    }

    // For a positive definite A, Lᵢⱼ² < Aᵢᵢ, so an entry that is not finite shows that A is not one.
    private static double CheckEntry(double value)
    {
        if (!double.IsFinite(value))
        {
            ThrowNotPositiveDefinite();
        }

        return value;
    }

    [DoesNotReturn]
    private static void ThrowNotPositiveDefinite() =>
        throw new NumericsArgumentException("The matrix must be positive definite.", "matrix");

    /// <summary>Number of rows and columns in the input.</summary>
    public int Order { get; }

    /// <summary>
    /// Factors a nonempty square matrix in double precision. Both triangles are read and must agree
    /// exactly after conversion. All entries must be finite and the matrix must be positive definite.
    /// </summary>
    /// <exception cref="NumericsArgumentException">The matrix does not meet these requirements.</exception>
    public static CholeskyFactorization Create<T>(in ReadOnlyTensorSpan<T> matrix) where T : struct, INumberBase<T>
    {
        var (order, _) = DenseMatrix.Shape(matrix, square: true);
        return new CholeskyFactorization(DenseMatrix.Copy(matrix, order, order), order);
    }

    /// <summary>Factors a symmetric positive definite matrix with scaled diagonal pivoting.</summary>
    /// <remarks>
    /// At each step choose the largest remaining Schur complement diagonal divided by its original
    /// diagonal, taking the first remaining entry on ties. The factor represents A[p, p] where
    /// p is the returned zero-based permutation. All solves take and return vectors in this order.
    /// The caller owns the permutation. Changing it does not change the factor.
    /// </remarks>
    /// <param name="matrix">A nonempty finite square matrix whose triangles agree exactly after conversion.</param>
    /// <param name="relativeTolerance">A finite threshold in [0, 1). Each selected ratio must exceed it.</param>
    /// <exception cref="NumericsArgumentException">The matrix is invalid or fails the pivot test.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="relativeTolerance"/> is not in [0, 1).</exception>
    public static (CholeskyFactorization Factor, int[] Permutation) CreatePivoted<T>(
        in ReadOnlyTensorSpan<T> matrix, double relativeTolerance) where T : struct, INumberBase<T> =>
        CreatePivoted(matrix, relativeTolerance, CancellationToken.None);

    internal static (CholeskyFactorization Factor, int[] Permutation) CreatePivoted<T>(
        in ReadOnlyTensorSpan<T> matrix, double relativeTolerance, CancellationToken cancellationToken)
        where T : struct, INumberBase<T>
    {
        if (!double.IsFinite(relativeTolerance) || relativeTolerance < 0 || relativeTolerance >= 1)
        {
            throw new ArgumentOutOfRangeException(nameof(relativeTolerance));
        }

        var (n, _) = DenseMatrix.Shape(matrix, square: true);
        var factor = new CholeskyFactorization(n);
        var lower = factor._factor;
        var permutation = DenseMatrix.IdentityPermutation(n);
        for (var i = 0; i < n; i++)
        {
            var diagonal = DenseMatrix.Read(matrix[i, i], nameof(matrix));
            if (diagonal <= 0)
            {
                throw new NumericsArgumentException("The diagonal must be positive.", nameof(matrix));
            }

            lower[i * n + i] = diagonal;
        }

        // Row k above the diagonal holds column k of L, so that each update reads and writes contiguous entries. The
        // diagonal of an unfinished row holds its current residual. Read off-diagonal entries through the permutation
        // as each new column is needed.
        for (var i = 0; i < n; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            factor.Pivot(matrix, permutation, i, relativeTolerance);
            // Row i is now in its final position. Mirror its prefix for the lower solve.
            for (var k = 0; k < i; k++)
            {
                lower[i * n + k] = lower[k * n + i];
            }

            var column = permutation[i];
            var pivot = Math.Sqrt(lower[i * n + i]);
            lower[i * n + i] = pivot;
            var entries = lower.AsSpan(i * n + i + 1, n - i - 1);
            for (var j = 0; j < entries.Length; j++)
            {
                var row = permutation[i + 1 + j];
                entries[j] = DenseMatrix.Read(matrix[row, column], nameof(matrix));
                if (entries[j] != DenseMatrix.Read(matrix[column, row], nameof(matrix)))
                {
                    throw new NumericsArgumentException("The matrix must be symmetric.", nameof(matrix));
                }
            }

            for (var k = 0; k < i; k++)
            {
                TensorPrimitives.FusedMultiplyAdd(lower.AsSpan(k * n + i + 1, entries.Length), -lower[k * n + i],
                    entries, entries);
            }

            for (var j = 0; j < entries.Length; j++)
            {
                var entry = CheckEntry(entries[j] / pivot);
                entries[j] = entry;
                ref var residual = ref lower[(i + 1 + j) * (n + 1)];
                residual = Math.FusedMultiplyAdd(-entry, entry, residual);
            }
        }

        return (factor, permutation);
    }

    private void Pivot<T>(in ReadOnlyTensorSpan<T> matrix, int[] permutation, int start, double relativeTolerance)
        where T : struct, INumberBase<T>
    {
        var best = relativeTolerance;
        var pivot = -1;
        for (var i = start; i < Order; i++)
        {
            var row = permutation[i];
            var ratio = _factor[i * Order + i] / DenseMatrix.Read(matrix[row, row], nameof(matrix));
            if (ratio > best)
            {
                best = ratio;
                pivot = i;
            }
        }

        if (pivot < 0)
        {
            throw new NumericsArgumentException(
                $"No remaining diagonal exceeds the relative tolerance at pivot {start}.", nameof(matrix));
        }

        if (pivot != start)
        {
            (permutation[start], permutation[pivot]) = (permutation[pivot], permutation[start]);
            for (var k = 0; k < start; k++)
            {
                var row = k * Order;
                (_factor[row + start], _factor[row + pivot]) = (_factor[row + pivot], _factor[row + start]);
            }

            var first = start * (Order + 1);
            var second = pivot * (Order + 1);
            (_factor[first], _factor[second]) = (_factor[second], _factor[first]);
        }
    }

    private ReadOnlyTensorSpan<double> FactorView => new(_factor, [Order, Order]);

    private Span<double> CopyRightHandSide(ReadOnlySpan<double> rightHandSide, Span<double> destination)
    {
        DenseMatrix.CheckVectors(rightHandSide, Order, destination, Order);
        var solution = destination[..Order];
        rightHandSide.CopyTo(solution);
        return solution;
    }

    /// <summary>Returns a row-major copy of the lower triangular factor.</summary>
    public double[] GetL()
    {
        var result = (double[])_factor.Clone();
        for (var i = 0; i < Order; i++)
        {
            result.AsSpan(i * Order + i + 1, Order - i - 1).Clear();
        }

        return result;
    }

    /// <summary>Returns a zero-based diagonal entry of the lower factor without copying the factor.</summary>
    public double GetLDiagonal(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Order);
        return _factor[index * Order + index];
    }

    // A projection may need to be recomputed at a wider scale even when
    // the input was normal and every rounded output is finite.
    internal void SolveLower(ReadOnlySpan<double> rightHandSide, Span<double> destination, out bool underflowed)
    {
        var solution = CopyRightHandSide(rightHandSide, destination);
        Triangular.SubstituteLower(FactorView, solution, out underflowed);
    }

    /// <summary>Solves a system with one right-hand side.</summary>
    /// <exception cref="OverflowException">An entry of the solution exceeds the range of double precision.</exception>
    public double[] Solve(ReadOnlySpan<double> rightHandSide)
    {
        var result = new double[Order];
        Solve(rightHandSide, result);
        return result;
    }

    /// <summary>
    /// Solves a system for subsequent dot products, retaining separate binary exponents when
    /// intermediate values or solution entries exceed the normal range of double precision.
    /// </summary>
    public ScaledLinearSolution SolveScaled(ReadOnlySpan<double> rightHandSide)
    {
        var values = new double[Order];
        CopyRightHandSide(rightHandSide, values);
        var exponents = Triangular.SubstituteScaled(FactorView, values);
        return new ScaledLinearSolution(values, exponents);
    }

    /// <summary>Writes the solution. The destination may overlap the right-hand side.</summary>
    /// <exception cref="OverflowException">An entry of the solution exceeds the range of double precision.</exception>
    public void Solve(ReadOnlySpan<double> rightHandSide, Span<double> destination)
    {
        var solution = CopyRightHandSide(rightHandSide, destination);
        var factor = FactorView;
        Triangular.Substitute(factor, solution, Triangle.Lower);
        Triangular.Substitute(factor, solution, Triangle.Upper);
    }

    /// <summary>Solves A X = B with one right-hand side per column, reusing both triangular factors.</summary>
    /// <remarks>Both matrices must have Order rows and the same column count. They may coincide exactly
    /// for an in-place solve. Otherwise their elements must not overlap.</remarks>
    /// <exception cref="OverflowException">An entry of the solution exceeds the range of double precision.</exception>
    public void SolveMany(in ReadOnlyTensorSpan<double> rightHandSide, in TensorSpan<double> destination)
    {
        Triangular.SolveBatch(FactorView, rightHandSide, destination, Triangle.Lower, solveUpper: true);
    }

    /// <summary>Solves L x = b, or Lᵀ x = b when transposed, directly from the stored factor.</summary>
    /// <remarks>The destination may overlap the right-hand side.</remarks>
    /// <exception cref="OverflowException">An entry of the solution exceeds the range of double precision.</exception>
    public void SolveLower(ReadOnlySpan<double> rightHandSide, Span<double> destination, bool transpose = false)
    {
        var solution = CopyRightHandSide(rightHandSide, destination);
        Triangular.Substitute(FactorView, solution, transpose ? Triangle.Upper : Triangle.Lower);
    }

    /// <summary>Solves L X = B, or Lᵀ X = B when transposed, with one right-hand side per column.</summary>
    /// <remarks>Both matrices must have Order rows and the same column count. They may coincide exactly
    /// for an in-place solve. Otherwise their elements must not overlap.</remarks>
    /// <exception cref="OverflowException">An entry of the solution exceeds the range of double precision.</exception>
    public void SolveLowerMany(in ReadOnlyTensorSpan<double> rightHandSide, in TensorSpan<double> destination,
        bool transpose = false)
    {
        Triangular.SolveBatch(FactorView, rightHandSide, destination, transpose ? Triangle.Upper : Triangle.Lower);
    }

    // Retain an independent range-loss flag for each in-place projection.
    internal void SolveLowerMany(in TensorSpan<double> columns, Span<bool> underflowed)
    {
        Triangular.SolveBatch(FactorView, columns, columns, Triangle.Lower, underflowed: underflowed);
    }
}
