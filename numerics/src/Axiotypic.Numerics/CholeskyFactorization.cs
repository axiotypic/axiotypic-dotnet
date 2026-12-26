// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

/// <summary>
/// Real Cholesky factorization A = L Lᵀ of a symmetric positive definite matrix.
/// The factorization owns its storage.
/// </summary>
public sealed partial class CholeskyFactorization
{
    // L with its mirror image above the diagonal, so that both triangular solves read along rows.
    private readonly double[] _factor;

    // The 1-norm of A. A symmetric permutation does not change it.
    private readonly Scaled _norm;

    private CholeskyFactorization(double[] factor, int order, Scaled norm)
    {
        Order = order;
        _factor = factor;
        _norm = norm;
    }

    // Factors the rows from the first up to the end, in the diagonal block that begins at the start. The products of the
    // columns before the block are already subtracted. Stops at a diagonal entry below the limit, before it changes the
    // row. Returns that row, or the end if there is none.
    private static int FactorRows(double[] matrix, int order, int start, int first, int end, bool checkSymmetry,
        double limit = double.NegativeInfinity)
    {
        for (var i = first; i < end; i++)
        {
            var row = matrix.AsSpan(i * order, i + 1);
            if (row[^1] < limit)
            {
                return i;
            }

            for (var j = start; j < row.Length; j++)
            {
                var sum = row[j];
                if (checkSymmetry && sum != matrix[j * order + i])
                {
                    throw new NumericsArgumentException("The matrix must be symmetric.", nameof(matrix));
                }

                // A vectorized product has a fixed cost that short rows do not repay.
                var x = row[start..j];
                var y = matrix.AsSpan(j * order + start, j - start);
                sum = x.Length < 32 ? SubtractProducts(sum, x, y) : sum - TensorPrimitives.Dot<double>(x, y);
                if (i == j)
                {
                    // The sum can be NaN if an earlier block has an entry that is not finite.
                    if (!(sum > 0))
                    {
                        ThrowNotPositiveDefinite();
                    }

                    row[j] = Math.Sqrt(sum);
                }
                else
                {
                    row[j] = matrix[j * order + i] = CheckEntry(sum / matrix[j * order + j]);
                }
            }
        }

        return end;
    }

    // Written directly in FactorRows, this loop can store the sum in memory at each step, which makes Create up to 60%
    // slower. In a method of its own, the sum stays in a register, even after the compiler inlines the method.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double SubtractProducts(double sum, ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        for (var i = 0; i < x.Length; i++)
        {
            sum = Math.FusedMultiplyAdd(-x[i], y[i], sum);
        }

        return sum;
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
    /// <remarks>
    /// If rounding can make the triangles differ, choose one with
    /// <see cref="Create{T}(in ReadOnlyTensorSpan{T}, Triangle)"/>.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The matrix does not meet these requirements.</exception>
    public static CholeskyFactorization Create<T>(in ReadOnlyTensorSpan<T> matrix) where T : struct, INumberBase<T>
    {
        var (order, _) = DenseMatrix.Shape(matrix, square: true);
        return FactorInPlace(DenseMatrix.Copy(matrix, order, order), order);
    }

    /// <summary>
    /// Factors the symmetric matrix that one triangle of a nonempty square matrix gives, in double precision.
    /// </summary>
    /// <remarks>
    /// The other triangle is not read, so its entries can differ or be NaN. Use this for a product such as F P Fᵀ, whose
    /// triangles can differ by rounding. It cannot find a matrix that is not symmetric by mistake.
    /// </remarks>
    /// <param name="matrix">The matrix that holds the triangle.</param>
    /// <param name="triangle">The triangle to read. It includes the diagonal.</param>
    /// <exception cref="NumericsArgumentException">
    /// The matrix is empty or not square, an entry of the triangle is not finite, or the symmetric matrix is not positive
    /// definite.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="triangle"/> is not a named value.</exception>
    public static CholeskyFactorization Create<T>(in ReadOnlyTensorSpan<T> matrix, Triangle triangle)
        where T : struct, INumberBase<T>
    {
        var (order, _) = DenseMatrix.Shape(matrix, square: true);
        return FactorInPlace(DenseMatrix.CopyTriangle(matrix, order, triangle), order);
    }

    // Checks that a matrix is symmetric, replaces it with its factor, and keeps it.
    private static CholeskyFactorization FactorInPlace(double[] factor, int order)
    {
        var norm = ConditionEstimate.Norm(factor, order);
        var inBlocks = order >= MinBlockedOrder && Vector.IsHardwareAccelerated;

        // The rows before the first small diagonal entry need no scales, so their part of L stays the same.
        var first = inBlocks ? 0 : FactorRows(factor, order, 0, 0, order, checkSymmetry: true, MinUnscaledDiagonal);
        if (first < order)
        {
            FactorRest(factor, order, first, inBlocks);
        }

        return new CholeskyFactorization(factor, order, norm);
    }

    // Factors the rows from the first given one, with scales if they need them. The rows before it are factored.
    private static void FactorRest(double[] factor, int order, int first, bool inBlocks)
    {
        if (!IsSymmetric(factor, order))
        {
            // This reports the first fault of a matrix that is not symmetric.
            FactorRows(factor, order, 0, first, order, checkSymmetry: true);
            return;
        }

        var scales = ChooseScales(factor, order, order + 1);
        if (scales is not null)
        {
            ScaleMatrix(factor, order, scales);
        }

        if (inBlocks)
        {
            FactorInBlocks(factor, order);
        }
        else
        {
            FactorRows(factor, order, 0, first, order, checkSymmetry: false);
        }

        if (scales is not null)
        {
            RestoreFactor(factor, order, scales);
        }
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

    /// <summary>
    /// Factors the symmetric matrix that one triangle of a square matrix gives, with scaled diagonal pivoting.
    /// </summary>
    /// <remarks>
    /// The other triangle is not read, so its entries can differ or be NaN. The pivots and the results are those of
    /// <see cref="CreatePivoted{T}(in ReadOnlyTensorSpan{T}, double)"/> for the symmetric matrix.
    /// </remarks>
    /// <param name="matrix">A nonempty square matrix that holds the triangle.</param>
    /// <param name="relativeTolerance">A finite threshold in [0, 1). Each selected ratio must exceed it.</param>
    /// <param name="triangle">The triangle to read. It includes the diagonal.</param>
    /// <exception cref="NumericsArgumentException">The matrix is invalid or fails the pivot test.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="relativeTolerance"/> is not in [0, 1), or <paramref name="triangle"/> is not a named value.
    /// </exception>
    public static (CholeskyFactorization Factor, int[] Permutation) CreatePivoted<T>(
        in ReadOnlyTensorSpan<T> matrix, double relativeTolerance, Triangle triangle) where T : struct, INumberBase<T>
    {
        var (order, _) = DenseMatrix.Shape(matrix, square: true);
        var symmetric = DenseMatrix.CopyTriangle(matrix, order, triangle);
        return CreatePivoted(new ReadOnlyTensorSpan<double>(symmetric, [order, order]), relativeTolerance,
            CancellationToken.None);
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
