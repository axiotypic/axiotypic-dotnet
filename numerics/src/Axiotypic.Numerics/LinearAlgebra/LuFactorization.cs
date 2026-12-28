// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics.LinearAlgebra;

/// <summary>
/// LU factorization with partial row pivoting. The rows of the input in <see cref="RowPermutation"/>
/// order equal L times U. The factorization owns its storage.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Solve(ReadOnlySpan{double})"/> and <see cref="SolveMany"/> keep a separate binary exponent for each
/// component when needed during the two triangular solves. The final entries must fit in a <see cref="double"/>.
/// </para>
/// <para>See <see href="https://doi.org/10.1002/wics.164">Higham (2011)</see>.</para>
/// </remarks>
public sealed class LuFactorization
{
    // The number of columns to factor before their products are subtracted from the rest of the matrix, and the fewest
    // pivots for which that is faster than updating every row after each column.
    private const int BlockWidth = 24;
    private const int MinBlockedCount = 72;

    private readonly double[] _packed;
    private readonly int[] _permutation;
    private readonly Scaled _norm;

    private LuFactorization(double[] packed, int rows, int columns)
    {
        RowCount = rows;
        ColumnCount = columns;
        _packed = packed;
        _permutation = DenseMatrix.IdentityPermutation(rows);
        if (rows == columns)
        {
            // The factors replace the matrix.
            _norm = ConditionEstimate.Norm(packed, columns);
        }

        // Without blocks, each column updates every row after it at once.
        var count = Math.Min(rows, columns);
        var inBlocks = count >= MinBlockedCount && CompensatedLanes.IsHardwareAccelerated;
        for (int start = 0, end; start < count; start = end)
        {
            // The first block also takes the columns left over, so that whole tiles cover the ones after each block.
            var width = start == 0 ? BlockWidth + columns % TrailingBlock.ColumnMultiple : BlockWidth;
            end = inBlocks ? Math.Min(start + width, count) : count;
            var hasZeroPivot = FactorColumns(start, end, inBlocks ? end : columns);
            HasZeroPivot |= hasZeroPivot;
            if (inBlocks && end < columns)
            {
                UpdateColumns(start, end, hasZeroPivot);
            }
        }

        // An entry that overflows stays non-finite, so checking the finished factors finds it.
        DenseMatrix.CheckResults(packed);
    }

    // Finishes the columns from start to end, and updates the ones after them up to the limit. Returns whether a pivot
    // is zero.
    private bool FactorColumns(int start, int end, int limit)
    {
        var packed = _packed;
        var (rows, columns) = (RowCount, ColumnCount);
        var hasZeroPivot = false;
        for (var k = start; k < end; k++)
        {
            var pivot = k;
            for (var i = k + 1; i < rows; i++)
            {
                if (Math.Abs(packed[i * columns + k]) > Math.Abs(packed[pivot * columns + k]))
                {
                    pivot = i;
                }
            }

            if (pivot != k)
            {
                // Move the already computed multipliers of L with the remaining row.
                (_permutation[pivot], _permutation[k]) = (_permutation[k], _permutation[pivot]);
                for (var j = 0; j < columns; j++)
                {
                    var a = pivot * columns + j;
                    var b = k * columns + j;
                    (packed[a], packed[b]) = (packed[b], packed[a]);
                }
            }

            var diagonal = packed[k * columns + k];
            if (diagonal == 0)
            {
                hasZeroPivot = true;
                continue;
            }

            var source = packed.AsSpan(k * columns + k + 1, limit - k - 1);
            for (var i = k + 1; i < rows; i++)
            {
                var multiplier = packed[i * columns + k] / diagonal;
                packed[i * columns + k] = multiplier;
                var row = packed.AsSpan(i * columns + k + 1, source.Length);
                VectorKernels.FusedMultiplyAdd(source, -multiplier, row, row);
            }
        }

        return hasZeroPivot;
    }

    // Subtracts the products of a finished block from the columns after it. Each entry loses the same products in the
    // same order as without blocks, with one rounding each, so the factors are the same.
    private void UpdateColumns(int start, int end, bool hasZeroPivot)
    {
        SubtractRows(start + 1, end, start, end);
        var bottom = hasZeroPivot ? end : RowCount - (RowCount - end) % TrailingBlock.TileRows;
        if (bottom > end)
        {
            TrailingBlock.Subtract(_packed, ColumnCount, start, end, bottom);
        }

        SubtractRows(bottom, RowCount, start, end);
    }

    // Does the same for some rows, one product of a row at a time. A column with a zero pivot has no products, and even
    // a product of zero could change the sign of a zero.
    private void SubtractRows(int first, int last, int start, int end)
    {
        for (var i = first; i < last; i++)
        {
            var row = _packed.AsSpan(i * ColumnCount + end, ColumnCount - end);
            for (var k = start; k < Math.Min(i, end); k++)
            {
                if (_packed[k * ColumnCount + k] != 0)
                {
                    VectorKernels.FusedMultiplyAdd(_packed.AsSpan(k * ColumnCount + end, row.Length),
                        -_packed[i * ColumnCount + k], row, row);
                }
            }
        }
    }

    /// <summary>Number of rows in the input.</summary>
    public int RowCount { get; }

    /// <summary>Number of columns in the input.</summary>
    public int ColumnCount { get; }

    /// <summary>True if an exact zero was found on the diagonal of U.</summary>
    /// <remarks>
    /// Rounding usually turns the zero pivot of a singular matrix into a small number, so false does not show that a
    /// solution is accurate. <see cref="EstimateReciprocalConditionNumber"/> is small for most such matrices.
    /// </remarks>
    public bool HasZeroPivot { get; }

    /// <summary>Original zero-based index of each factored row.</summary>
    public ReadOnlySpan<int> RowPermutation => _permutation;

    /// <summary>Factors a real, finite, nonempty rectangular matrix in double precision.</summary>
    /// <exception cref="OverflowException">A result exceeds the range of double precision.</exception>
    public static LuFactorization Create<T>(in ReadOnlyTensorSpan<T> matrix) where T : struct, INumberBase<T>
    {
        var (rows, columns) = DenseMatrix.Shape(matrix);
        return new LuFactorization(DenseMatrix.Copy(matrix, rows, columns), rows, columns);
    }

    /// <summary>Returns a new matrix with the unit lower trapezoidal L, m by min(m,n).</summary>
    public NumericMatrix<double> GetL()
    {
        var width = Math.Min(RowCount, ColumnCount);
        var result = new double[RowCount * width];
        for (var i = 0; i < RowCount; i++)
        {
            _packed.AsSpan(i * ColumnCount, Math.Min(i, width)).CopyTo(result.AsSpan(i * width));
            if (i < width)
            {
                result[i * width + i] = 1;
            }
        }

        return new(result, RowCount, width);
    }

    /// <summary>Returns a new matrix with the upper trapezoidal U, min(m,n) by n.</summary>
    public NumericMatrix<double> GetU()
    {
        var height = Math.Min(RowCount, ColumnCount);
        var result = new double[height * ColumnCount];
        for (var i = 0; i < height; i++)
        {
            var index = i * ColumnCount + i;
            _packed.AsSpan(index, ColumnCount - i).CopyTo(result.AsSpan(index));
        }

        return new(result, height, ColumnCount);
    }

    /// <summary>
    /// Estimates how close a square matrix is to a singular one, as 1 / (‖A‖₁ ‖A⁻¹‖₁). The result is between 0 and 1.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The 1-norm ‖A‖₁ is the largest sum of the absolute values in a column. A small result is a warning. To judge
    /// roughly how far a small change in the matrix or in the right-hand side can change the solution, divide its
    /// relative size by the result. At 2⁻⁵² (2.2e-16) or less, rounding alone can change every digit of a solution.
    /// </para>
    /// <para>
    /// A large result does not show that a solution is accurate. The method tries a few directions, and can miss one in
    /// which the matrix is nearly singular. In exact arithmetic the result is an upper bound on the true value. In
    /// practice it is seldom more than three times as large. A solution can also be inaccurate if entries of U
    /// are much larger than those of the matrix.
    /// </para>
    /// <para>
    /// The result depends on the units of the rows and columns, so a system with very different units can have a small
    /// value and an accurate solution. <see cref="Solve(ReadOnlySpan{double})"/> therefore does not check it.
    /// </para>
    /// <para>
    /// The result is zero if a pivot is zero or the estimated condition number exceeds the range of double precision.
    /// If ‖A‖₁ is below 1e-270, it can also be zero for a condition number above 1e250.
    /// </para>
    /// <para>The method takes as long as several solves with one right-hand side, and does not keep the result.</para>
    /// <para>
    /// See <see href="https://doi.org/10.1137/0911047">Higham (1990)</see> for the method and
    /// <see href="https://doi.org/10.1137/S0895479899356080">Higham and Tisseur (2000)</see> for its accuracy.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">The matrix is rectangular.</exception>
    public double EstimateReciprocalConditionNumber()
    {
        if (RowCount != ColumnCount)
        {
            throw new InvalidOperationException("A condition number requires a square matrix.");
        }

        return HasZeroPivot ? 0 : ConditionEstimate.GetReciprocal(_packed, RowCount, _norm, isSymmetric: false);
    }

    /// <summary>Solves a nonsingular square system with one right-hand side.</summary>
    /// <exception cref="InvalidOperationException">The matrix is rectangular or U has a zero pivot.</exception>
    /// <exception cref="OverflowException">An entry of the solution exceeds the range of double precision.</exception>
    public double[] Solve(ReadOnlySpan<double> rightHandSide)
    {
        var result = new double[ColumnCount];
        Solve(rightHandSide, result);
        return result;
    }

    /// <summary>Writes the solution of a square system. The destination may overlap the right-hand side.</summary>
    /// <exception cref="InvalidOperationException">The matrix is rectangular or U has a zero pivot.</exception>
    /// <exception cref="OverflowException">An entry of the solution exceeds the range of double precision.</exception>
    public void Solve(ReadOnlySpan<double> rightHandSide, Span<double> destination)
    {
        EnsureSolvable();
        DenseMatrix.CheckVectors(rightHandSide, RowCount, destination, ColumnCount);
        var buffer = ArrayPool<double>.Shared.Rent(RowCount);
        try
        {
            var work = buffer.AsSpan(0, RowCount);
            for (var i = 0; i < RowCount; i++)
            {
                work[i] = rightHandSide[_permutation[i]];
            }

            var factors = new ReadOnlyTensorSpan<double>(_packed, [RowCount, ColumnCount]);
            Triangular.SolveFactored(factors, work, unitLower: true);
            work.CopyTo(destination);
        }
        finally
        {
            ArrayPool<double>.Shared.Return(buffer);
        }
    }

    /// <summary>Solves A X = B with one right-hand side per column, applying the stored row permutation.</summary>
    /// <remarks>Both matrices must have RowCount rows and the same column count. They may coincide exactly
    /// for an in-place solve. Otherwise their elements must not overlap.</remarks>
    /// <exception cref="InvalidOperationException">The matrix is rectangular or U has a zero pivot.</exception>
    /// <exception cref="OverflowException">An entry of the solution exceeds the range of double precision.</exception>
    public void SolveMany(in ReadOnlyTensorSpan<double> rightHandSide, in TensorSpan<double> destination)
    {
        EnsureSolvable();
        var factors = new ReadOnlyTensorSpan<double>(_packed, [RowCount, ColumnCount]);
        Triangular.SolveBatch(factors, rightHandSide, destination, Triangle.Lower,
            unitDiagonal: true, solveUpper: true, permutation: _permutation);
    }

    /// <summary>Returns a new matrix with the inverse of a nonsingular square matrix.</summary>
    /// <remarks>
    /// Use this to read entries of the inverse. To solve A x = b, use <see cref="Solve(ReadOnlySpan{double})"/>. It is
    /// faster and can leave a smaller residual b − A x if A is nearly singular.
    /// <see cref="EstimateReciprocalConditionNumber"/> warns of most such matrices, and this method does not check it.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The matrix is rectangular or U has a zero pivot.</exception>
    /// <exception cref="OverflowException">An entry of the inverse exceeds the range of double precision.</exception>
    public NumericMatrix<double> GetInverse()
    {
        EnsureSolvable();
        var order = RowCount;
        var inverse = new double[_packed.Length];
        var factors = new ReadOnlyTensorSpan<double>(_packed, [order, order]);
        using var buffer = new PooledBuffer<double>(order * Math.Min(order, SolvePanels.MaxWidth));
        for (int first = 0, width; first < order; first += width)
        {
            // These columns of L⁻¹ are zero before the first row, so solve for the rest of them.
            width = Math.Min(order - first, SolvePanels.MaxWidth);
            var panel = buffer.Values[..(order * width)];
            Triangular.InvertPanel(factors, panel, width, first, unitLower: true);

            // The factors are those of the rows in another order, which is the order of the columns here.
            for (var i = 0; i < order; i++)
            {
                for (var j = 0; j < width; j++)
                {
                    inverse[i * order + _permutation[first + j]] = panel[i * width + j];
                }
            }
        }

        return new(inverse, order, order);
    }

    private void EnsureSolvable()
    {
        if (RowCount != ColumnCount || HasZeroPivot)
        {
            throw new InvalidOperationException("An LU solve or inverse requires a square matrix with nonzero pivots.");
        }
    }
}
