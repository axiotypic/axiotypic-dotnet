// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

/// <summary>
/// LU factorization with partial row pivoting. The rows of the input in <see cref="RowPermutation"/>
/// order equal L times U. The factorization owns its storage.
/// </summary>
public sealed class LuFactorization
{
    private readonly double[] _packed;
    private readonly int[] _permutation;

    private LuFactorization(double[] packed, int rows, int columns)
    {
        RowCount = rows;
        ColumnCount = columns;
        _packed = packed;
        _permutation = DenseMatrix.IdentityPermutation(rows);

        for (var k = 0; k < Math.Min(rows, columns); k++)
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
                HasZeroPivot = true;
                continue;
            }

            var source = packed.AsSpan(k * columns + k + 1, columns - k - 1);
            for (var i = k + 1; i < rows; i++)
            {
                var multiplier = packed[i * columns + k] / diagonal;
                packed[i * columns + k] = multiplier;
                var row = packed.AsSpan(i * columns + k + 1, source.Length);
                TensorPrimitives.FusedMultiplyAdd(source, -multiplier, row, row);
            }
        }

        // An entry that overflows stays non-finite, so checking the finished factors finds it.
        DenseMatrix.CheckResults(packed);
    }

    /// <summary>Number of rows in the input.</summary>
    public int RowCount { get; }

    /// <summary>Number of columns in the input.</summary>
    public int ColumnCount { get; }

    /// <summary>True if an exact zero was found on the diagonal of U.</summary>
    public bool HasZeroPivot { get; }

    /// <summary>Original zero-based index of each factored row.</summary>
    public ReadOnlySpan<int> RowPermutation => _permutation;

    /// <summary>Factors a finite, nonempty rectangular matrix in double precision.</summary>
    /// <exception cref="OverflowException">A result exceeds the range of double precision.</exception>
    public static LuFactorization Create<T>(in ReadOnlyTensorSpan<T> matrix) where T : struct, INumberBase<T>
    {
        var (rows, columns) = DenseMatrix.Shape(matrix);
        return new LuFactorization(DenseMatrix.Copy(matrix, rows, columns), rows, columns);
    }

    /// <summary>Returns unit lower trapezoidal L of shape m by min(m,n) in row-major order.</summary>
    public double[] GetL()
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

        return result;
    }

    /// <summary>Returns upper trapezoidal U of shape min(m,n) by n in row-major order.</summary>
    public double[] GetU()
    {
        var height = Math.Min(RowCount, ColumnCount);
        var result = new double[height * ColumnCount];
        for (var i = 0; i < height; i++)
        {
            var index = i * ColumnCount + i;
            _packed.AsSpan(index, ColumnCount - i).CopyTo(result.AsSpan(index));
        }

        return result;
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
            Triangular.Substitute(factors, work, Triangle.Lower, unitDiagonal: true);
            Triangular.Substitute(factors, work, Triangle.Upper);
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

    private void EnsureSolvable()
    {
        if (RowCount != ColumnCount || HasZeroPivot)
        {
            throw new InvalidOperationException("An LU solve requires a square matrix with nonzero pivots.");
        }
    }
}
