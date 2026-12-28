// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics.LinearAlgebra;

/// <summary>An immutable matrix that stores only some of its entries. The others are zero.</summary>
/// <remarks>
/// <para>
/// The entries are in compressed rows. Those of row <c>i</c> are at positions <c>RowOffsets[i]</c> up to, but not
/// including, <c>RowOffsets[i + 1]</c> of <see cref="ColumnIndices"/> and <see cref="Values"/>. The columns of a row
/// increase, so no entry repeats. A stored value can be zero.
/// </para>
/// <para>
/// Create one with <see cref="SparseMatrix"/> and multiply it with
/// <see cref="Matrix.MultiplyVector{T}(SparseMatrix{T}, ReadOnlySpan{T}, Span{T})"/>. The matrix owns its storage, so
/// several threads can read it at once.
/// </para>
/// </remarks>
/// <typeparam name="T">The type of the values.</typeparam>
public sealed class SparseMatrix<T> where T : struct, IFloatingPointIeee754<T>
{
    private readonly int[] _rowOffsets;
    private readonly int[] _columnIndices;
    private readonly T[] _values;

    // The caller has checked the arrays and gives up the right to change them.
    internal SparseMatrix(int columnCount, int[] rowOffsets, int[] columnIndices, T[] values)
    {
        ColumnCount = columnCount;
        _rowOffsets = rowOffsets;
        _columnIndices = columnIndices;
        _values = values;
    }

    /// <summary>Gets the number of rows.</summary>
    public int RowCount => _rowOffsets.Length - 1;

    /// <summary>Gets the number of columns.</summary>
    public int ColumnCount { get; }

    /// <summary>Gets the number of stored entries, including those whose value is zero.</summary>
    public int StoredCount => _values.Length;

    /// <summary>Gets the position of the first entry of each row, and then the number of entries.</summary>
    public ReadOnlySpan<int> RowOffsets => _rowOffsets;

    /// <summary>Gets the zero-based column of each entry.</summary>
    public ReadOnlySpan<int> ColumnIndices => _columnIndices;

    /// <summary>Gets the value of each entry.</summary>
    public ReadOnlySpan<T> Values => _values;

    /// <summary>Gets the value at a position, which is zero if no entry is stored there.</summary>
    /// <remarks>This searches the row. To read a whole row, use <see cref="RowColumns"/> and
    /// <see cref="RowValues"/>.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The position is outside the matrix.</exception>
    public T this[int row, int column]
    {
        get
        {
            var columns = RowColumns(row);
            ArgumentOutOfRangeException.ThrowIfNegative(column);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, ColumnCount);
            var position = columns.BinarySearch(column);
            return position < 0 ? T.Zero : _values[_rowOffsets[row] + position];
        }
    }

    /// <summary>Gets the zero-based column of each entry of a row, in increasing order.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The row is outside the matrix.</exception>
    public ReadOnlySpan<int> RowColumns(int row)
    {
        var (start, length) = Range(row);
        return _columnIndices.AsSpan(start, length);
    }

    /// <summary>Gets the value of each entry of a row, in the order of <see cref="RowColumns"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The row is outside the matrix.</exception>
    public ReadOnlySpan<T> RowValues(int row)
    {
        var (start, length) = Range(row);
        return _values.AsSpan(start, length);
    }

    /// <summary>Copies rows into a new matrix, in the order given. A row can be repeated or left out.</summary>
    /// <param name="rows">The zero-based index of each row to copy.</param>
    /// <exception cref="NumericsArgumentException">A row is outside the matrix, or the result has too many entries or
    /// rows for an array.</exception>
    public SparseMatrix<T> SelectRows(ReadOnlySpan<int> rows)
    {
        // Repeated rows can make a result much larger than this matrix, so add up its size first.
        var count = 0L;
        for (var i = 0; i < rows.Length; i++)
        {
            if ((uint)rows[i] >= (uint)RowCount)
            {
                throw new NumericsArgumentException(
                    $"Index {i} selects row {rows[i]}, but the matrix has {RowCount} rows.", nameof(rows));
            }

            count += Range(rows[i]).Length;
        }

        if (Math.Max(count, rows.Length + 1L) > Array.MaxLength)
        {
            throw new NumericsArgumentException("The selected rows are too large for one matrix.", nameof(rows));
        }

        var offsets = new int[rows.Length + 1];
        var columnIndices = new int[count];
        var values = new T[count];
        for (var i = 0; i < rows.Length; i++)
        {
            var (start, length) = Range(rows[i]);
            _columnIndices.AsSpan(start, length).CopyTo(columnIndices.AsSpan(offsets[i]));
            _values.AsSpan(start, length).CopyTo(values.AsSpan(offsets[i]));
            offsets[i + 1] = offsets[i] + length;
        }

        return new SparseMatrix<T>(ColumnCount, offsets, columnIndices, values);
    }

    /// <summary>Multiplies each column by a factor and returns the result as a new matrix.</summary>
    /// <remarks>The result stores the same entries, even where the product is zero. Scaling does not center a column,
    /// because subtracting a mean would replace almost every zero.</remarks>
    /// <param name="factors">One factor for each column.</param>
    /// <exception cref="NumericsArgumentException">The number of factors is not the number of columns.</exception>
    public SparseMatrix<T> ScaleColumns(ReadOnlySpan<T> factors)
    {
        if (factors.Length != ColumnCount)
        {
            throw new NumericsArgumentException("Supply one factor for each column.", nameof(factors));
        }

        var values = new T[_values.Length];
        for (var k = 0; k < values.Length; k++)
        {
            values[k] = _values[k] * factors[_columnIndices[k]];
        }

        // Nothing can change the positions of the entries, so both matrices can use the same arrays.
        return new SparseMatrix<T>(ColumnCount, _rowOffsets, _columnIndices, values);
    }

    private (int Start, int Length) Range(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, RowCount);
        return (_rowOffsets[row], _rowOffsets[row + 1] - _rowOffsets[row]);
    }
}
