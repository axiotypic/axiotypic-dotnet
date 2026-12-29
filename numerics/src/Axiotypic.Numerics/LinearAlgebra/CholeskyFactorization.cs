// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics.LinearAlgebra;

/// <summary>
/// Real Cholesky factorization A = L Lᵀ of a symmetric positive definite matrix.
/// The factorization owns its storage.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Solve(ReadOnlySpan{double})"/> and <see cref="SolveMany"/> keep a separate binary exponent for each
/// component when needed during the two triangular solves. Use <see cref="SolveScaled"/> to retain those exponents
/// in the result.
/// </para>
/// <para>See <see href="https://doi.org/10.1002/wics.18">Higham (2009)</see>.</para>
/// </remarks>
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
    // row. Returns that row, or the end if there is none. If the matrix is not positive definite, returns a negative
    // number.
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
                    throw NotSymmetricError();
                }

                // A vectorized product has a fixed cost that short rows do not repay.
                var x = row[start..j];
                var y = matrix.AsSpan(j * order + start, j - start);
                sum = x.Length < 32 ? SubtractProducts(sum, x, y) : sum - PinnedPrimitives.Dot<double>(x, y);
                if (i == j)
                {
                    // The sum can be NaN if an earlier block has an entry that is not finite.
                    if (!(sum > 0))
                    {
                        return NotPositiveDefinite;
                    }

                    row[j] = Math.Sqrt(sum);
                }
                else
                {
                    // For a positive definite A, Lᵢⱼ² < Aᵢᵢ, so an entry that is not finite shows that A is not one.
                    var entry = sum / matrix[j * order + j];
                    if (!double.IsFinite(entry))
                    {
                        return NotPositiveDefinite;
                    }

                    row[j] = matrix[j * order + i] = entry;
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

    private const int NotPositiveDefinite = -1;

    private static NumericsArgumentException NotPositiveDefiniteError() =>
        new("The matrix must be positive definite.", "matrix");

    private static NumericsArgumentException NotSymmetricError() => new("The matrix must be symmetric.", "matrix");

    /// <summary>Number of rows and columns in the input.</summary>
    public int Order { get; }

    /// <summary>
    /// Factors a nonempty square matrix in double precision. Both triangles are read and must agree
    /// exactly after conversion. All entries must be real and finite, and the matrix must be positive definite.
    /// </summary>
    /// <remarks>
    /// If rounding can make the triangles differ, choose one with
    /// <see cref="Create{T}(in ReadOnlyTensorSpan{T}, Triangle)"/>. If a matrix that is not positive definite is an
    /// ordinary result, use <see cref="TryCreate{T}(in ReadOnlyTensorSpan{T}, out CholeskyFactorization?)"/>.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The matrix does not meet these requirements.</exception>
    public static CholeskyFactorization Create<T>(in ReadOnlyTensorSpan<T> matrix) where T : struct, INumberBase<T>
    {
        var (order, _) = DenseMatrix.Shape(matrix, square: true);
        return FactorInPlace(DenseMatrix.Copy(matrix, order, order), order, requireSymmetry: false)
            ?? throw NotPositiveDefiniteError();
    }

    /// <summary>
    /// Factors the symmetric matrix that one triangle of a nonempty square matrix gives, in double precision.
    /// </summary>
    /// <remarks>
    /// The other triangle is not read, so its entries can differ or be NaN. Use this for a product such as F P Fᵀ, whose
    /// triangles can differ by rounding. Choosing a triangle skips the symmetry check.
    /// </remarks>
    /// <param name="matrix">The matrix that holds the triangle.</param>
    /// <param name="triangle">The triangle to read. It includes the diagonal.</param>
    /// <exception cref="NumericsArgumentException">
    /// The matrix is empty or not square, an entry of the triangle is not real and finite, or the symmetric matrix is
    /// not positive definite.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="triangle"/> is not a named value.</exception>
    public static CholeskyFactorization Create<T>(in ReadOnlyTensorSpan<T> matrix, Triangle triangle)
        where T : struct, INumberBase<T>
    {
        var (order, _) = DenseMatrix.Shape(matrix, square: true);
        return FactorInPlace(DenseMatrix.CopyTriangle(matrix, order, triangle), order, requireSymmetry: false)
            ?? throw NotPositiveDefiniteError();
    }

    /// <summary>
    /// Factors a nonempty square matrix in double precision if it is positive definite. Both triangles are read and must
    /// agree exactly after conversion.
    /// </summary>
    /// <remarks>
    /// Use this where a matrix that is not positive definite is an ordinary result, as in a trial step of an optimizer.
    /// The other requirements are those of <see cref="Create{T}(in ReadOnlyTensorSpan{T})"/>. A matrix that does not
    /// meet them is an error, even if it is not positive definite either.
    /// </remarks>
    /// <param name="matrix">The matrix to factor.</param>
    /// <param name="factorization">The factorization, or null if the matrix is not positive definite.</param>
    /// <returns>Whether the matrix is positive definite. Rounding can decide this for a nearly singular matrix.</returns>
    /// <exception cref="NumericsArgumentException">
    /// The matrix is empty, not square or not symmetric, or has an entry that is not real and finite.
    /// </exception>
    public static bool TryCreate<T>(in ReadOnlyTensorSpan<T> matrix,
        [NotNullWhen(true)] out CholeskyFactorization? factorization) where T : struct, INumberBase<T>
    {
        var (order, _) = DenseMatrix.Shape(matrix, square: true);
        factorization = FactorInPlace(DenseMatrix.Copy(matrix, order, order), order, requireSymmetry: true);
        return factorization is not null;
    }

    /// <summary>
    /// Factors the symmetric matrix that one triangle of a nonempty square matrix gives, in double precision, if it is
    /// positive definite.
    /// </summary>
    /// <remarks>The other triangle is not read, so its entries can differ or be NaN.</remarks>
    /// <param name="matrix">The matrix that holds the triangle.</param>
    /// <param name="triangle">The triangle to read. It includes the diagonal.</param>
    /// <param name="factorization">
    /// The factorization, or null if the symmetric matrix is not positive definite.
    /// </param>
    /// <returns>
    /// Whether the symmetric matrix is positive definite. Rounding can decide this for a nearly singular matrix.
    /// </returns>
    /// <exception cref="NumericsArgumentException">
    /// The matrix is empty or not square, or an entry of the triangle is not real and finite.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="triangle"/> is not a named value.</exception>
    public static bool TryCreate<T>(in ReadOnlyTensorSpan<T> matrix, Triangle triangle,
        [NotNullWhen(true)] out CholeskyFactorization? factorization) where T : struct, INumberBase<T>
    {
        var (order, _) = DenseMatrix.Shape(matrix, square: true);
        factorization = FactorInPlace(DenseMatrix.CopyTriangle(matrix, order, triangle), order, requireSymmetry: false);
        return factorization is not null;
    }

    // Replaces a symmetric matrix with its factor, and keeps it. Returns null if a row shows that the matrix is not
    // positive definite. Throws if a row up to that one is not symmetric, or any row if symmetry is required.
    private static CholeskyFactorization? FactorInPlace(double[] factor, int order, bool requireSymmetry)
    {
        var norm = ConditionEstimate.Norm(factor, order);
        var inBlocks = order >= MinBlockedOrder && Vector.IsHardwareAccelerated;

        // The rows before the first small diagonal entry need no scales, so their part of L stays the same.
        var first = inBlocks ? 0 : FactorRows(factor, order, 0, 0, order, checkSymmetry: true, MinUnscaledDiagonal);

        // Each entry of L is written with its mirror image, so this finds a difference in the rows that remain.
        var isSymmetric = first == order || IsSymmetric(factor, order);
        if (requireSymmetry && !isSymmetric)
        {
            throw NotSymmetricError();
        }

        if (first == NotPositiveDefinite
            || (first < order && !TryFactorRest(factor, order, first, inBlocks, isSymmetric)))
        {
            return null;
        }

        return new CholeskyFactorization(factor, order, norm);
    }

    // Factors the rows from the first given one, with scales if they need them. The rows before it are factored. Returns
    // false if the matrix is not positive definite.
    private static bool TryFactorRest(double[] factor, int order, int first, bool inBlocks, bool isSymmetric)
    {
        if (!isSymmetric)
        {
            // This throws, unless a row before the first difference shows that the matrix is not positive definite.
            FactorRows(factor, order, 0, first, order, checkSymmetry: true);
            return false;
        }

        var scales = ChooseScales(factor, order, order + 1);
        if (scales is not null)
        {
            ScaleMatrix(factor, order, scales);
        }

        var isPositiveDefinite = inBlocks ? TryFactorInBlocks(factor, order)
            : FactorRows(factor, order, 0, first, order, checkSymmetry: false) == order;
        if (isPositiveDefinite && scales is not null)
        {
            RestoreFactor(factor, order, scales);
        }

        return isPositiveDefinite;
    }

    /// <summary>Factors a symmetric positive definite matrix with scaled diagonal pivoting.</summary>
    /// <remarks>
    /// <para>
    /// At each step choose the largest remaining Schur complement diagonal divided by its original
    /// diagonal, taking the first remaining entry on ties. The factor represents A[p, p] where
    /// p is the returned zero-based permutation. All solves take and return vectors in this order.
    /// The caller owns the permutation. Changing it does not change the factor.
    /// </para>
    /// <para>
    /// See <see href="https://www.netlib.org/lapack/lawnspdf/lawn161.pdf">Lucas (2004)</see> for the method with the
    /// largest remaining diagonal entry as the pivot.
    /// </para>
    /// </remarks>
    /// <param name="matrix">
    /// A nonempty, real, finite square matrix whose triangles agree exactly after conversion.
    /// </param>
    /// <param name="relativeTolerance">A finite threshold in [0, 1). Each selected ratio must exceed it.</param>
    /// <exception cref="NumericsArgumentException">The matrix is invalid or fails the pivot test.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="relativeTolerance"/> is not in [0, 1).</exception>
    public static (CholeskyFactorization Factor, int[] Permutation) CreatePivoted<T>(
        in ReadOnlyTensorSpan<T> matrix, double relativeTolerance) where T : struct, INumberBase<T> =>
        CreatePivoted(matrix, relativeTolerance, null, CancellationToken.None);

    /// <summary>
    /// Factors the symmetric matrix that one triangle of a square matrix gives, with scaled diagonal pivoting.
    /// </summary>
    /// <remarks>
    /// The other triangle is not read, so its entries can differ or be NaN. The pivots, the results and any exception are
    /// those of <see cref="CreatePivoted{T}(in ReadOnlyTensorSpan{T}, double)"/> for the symmetric matrix.
    /// </remarks>
    /// <param name="matrix">A nonempty square matrix that holds the triangle.</param>
    /// <param name="relativeTolerance">A finite threshold in [0, 1). Each selected ratio must exceed it.</param>
    /// <param name="triangle">The triangle to read. It includes the diagonal.</param>
    /// <exception cref="NumericsArgumentException">The matrix is invalid or fails the pivot test.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="relativeTolerance"/> is not in [0, 1), or <paramref name="triangle"/> is not a named value.
    /// </exception>
    public static (CholeskyFactorization Factor, int[] Permutation) CreatePivoted<T>(
        in ReadOnlyTensorSpan<T> matrix, double relativeTolerance, Triangle triangle)
        where T : struct, INumberBase<T> =>
        CreatePivoted(matrix, relativeTolerance, triangle, CancellationToken.None);

    private ReadOnlyTensorSpan<double> FactorView => new(_factor, [Order, Order]);

    private Span<double> CopyRightHandSide(ReadOnlySpan<double> rightHandSide, Span<double> destination)
    {
        DenseMatrix.CheckVectors(rightHandSide, Order, destination, Order);
        var solution = destination[..Order];
        rightHandSide.CopyTo(solution);
        return solution;
    }

    /// <summary>Returns a new matrix with the lower triangular factor, and zeros above its diagonal.</summary>
    public NumericMatrix<double> GetL() => new(CopyL(), Order, Order);

    // For code in the libraries that reads the entries row by row from one array.
    internal double[] CopyL()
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
        var exponents = Triangular.SolveFactored(FactorView, values, keepScale: true);
        return new ScaledLinearSolution(values, exponents);
    }

    /// <summary>Writes the solution. The destination may overlap the right-hand side.</summary>
    /// <exception cref="OverflowException">An entry of the solution exceeds the range of double precision.</exception>
    public void Solve(ReadOnlySpan<double> rightHandSide, Span<double> destination)
    {
        var solution = CopyRightHandSide(rightHandSide, destination);
        Triangular.SolveFactored(FactorView, solution);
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
