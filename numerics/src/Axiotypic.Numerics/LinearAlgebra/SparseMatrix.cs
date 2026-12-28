// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics.LinearAlgebra;

/// <summary>Creates sparse matrices. Every method copies its inputs.</summary>
public static class SparseMatrix
{
    /// <summary>Creates a matrix from entries in any order, each with a row, a column and a value.</summary>
    /// <remarks>
    /// Entries with the same row and column are added together in the order given. An entry whose value or sum is zero
    /// is still stored. Values can be NaN or infinite.
    /// </remarks>
    /// <param name="rowCount">The number of rows, which can be zero.</param>
    /// <param name="columnCount">The number of columns, which can be zero.</param>
    /// <param name="rows">The zero-based row of each entry.</param>
    /// <param name="columns">The zero-based column of each entry.</param>
    /// <param name="values">The value of each entry.</param>
    /// <exception cref="ArgumentOutOfRangeException">A count is negative, or there are too many rows for an
    /// array.</exception>
    /// <exception cref="NumericsArgumentException">The spans differ in length, or an entry is outside the
    /// matrix.</exception>
    public static SparseMatrix<T> FromCoordinates<T>(int rowCount, int columnCount, ReadOnlySpan<int> rows,
        ReadOnlySpan<int> columns, ReadOnlySpan<T> values)
        where T : struct, IFloatingPointIeee754<T>
    {
        ValidateShape(rowCount, columnCount);
        if (rows.Length != values.Length)
        {
            throw new NumericsArgumentException("Supply one row for each value.", nameof(rows));
        }

        if (columns.Length != values.Length)
        {
            throw new NumericsArgumentException("Supply one column for each value.", nameof(columns));
        }

        for (var k = 0; k < values.Length; k++)
        {
            if ((uint)rows[k] >= (uint)rowCount)
            {
                throw new NumericsArgumentException(
                    $"Entry {k} is in row {rows[k]}, but the matrix has {rowCount} rows.", nameof(rows));
            }

            CheckColumn(columns[k], k, columnCount, nameof(columns));
        }

        var offsets = new int[rowCount + 1];
        foreach (var row in rows)
        {
            offsets[row + 1]++;
        }

        for (var i = 0; i < rowCount; i++)
        {
            offsets[i + 1] += offsets[i];
        }

        // Put each entry in its row as a single number, with the column above the position in the input. Sorting a
        // row's numbers then keeps duplicates in the order given, and the cost does not depend on the column count.
        using var scratch = new PooledBuffer<long>(values.Length);
        var keys = scratch.Values;
        for (var k = 0; k < values.Length; k++)
        {
            keys[offsets[rows[k]]++] = ((long)columns[k] << 32) | (uint)k;
        }

        // Each offset has moved to the end of its row, which is the start of the next.
        offsets.AsSpan(0, rowCount).CopyTo(offsets.AsSpan(1));
        offsets[0] = 0;
        var count = 0;
        for (var i = 0; i < rowCount; i++)
        {
            var row = keys[offsets[i]..offsets[i + 1]];
            row.Sort();
            for (var k = 0; k < row.Length; k++)
            {
                count += k == 0 || row[k] >> 32 != row[k - 1] >> 32 ? 1 : 0;
            }
        }

        var columnIndices = new int[count];
        var sums = new T[count];
        var next = 0;
        var start = 0;
        for (var i = 0; i < rowCount; i++)
        {
            var row = keys[start..offsets[i + 1]];
            start = offsets[i + 1];
            for (var k = 0; k < row.Length; k++)
            {
                var value = values[(int)(uint)row[k]];
                if (k == 0 || row[k] >> 32 != row[k - 1] >> 32)
                {
                    columnIndices[next] = (int)(row[k] >> 32);
                    sums[next++] = value;
                }
                else
                {
                    sums[next - 1] += value;
                }
            }

            offsets[i + 1] = next;
        }

        return new SparseMatrix<T>(columnCount, offsets, columnIndices, sums);
    }

    /// <summary>Creates a matrix from compressed rows, the layout that <see cref="SparseMatrix{T}"/> uses.</summary>
    /// <remarks>Use <see cref="FromCoordinates"/> for entries that are not sorted or that repeat a column.</remarks>
    /// <param name="rowCount">The number of rows, which can be zero.</param>
    /// <param name="columnCount">The number of columns, which can be zero.</param>
    /// <param name="rowOffsets">The position of the first entry of each row, and then the number of entries.</param>
    /// <param name="columnIndices">The zero-based column of each entry, increasing within each row.</param>
    /// <param name="values">The value of each entry. Zero, NaN and infinity are all stored.</param>
    /// <exception cref="ArgumentOutOfRangeException">A count is negative, or there are too many rows for an
    /// array.</exception>
    /// <exception cref="NumericsArgumentException">The offsets do not divide the entries into rows, the lengths
    /// disagree, or the columns of a row are out of range or do not increase.</exception>
    public static SparseMatrix<T> FromCompressedRows<T>(int rowCount, int columnCount, ReadOnlySpan<int> rowOffsets,
        ReadOnlySpan<int> columnIndices, ReadOnlySpan<T> values)
        where T : struct, IFloatingPointIeee754<T>
    {
        ValidateShape(rowCount, columnCount);
        if (rowOffsets.Length != rowCount + 1)
        {
            throw new NumericsArgumentException("Supply one offset for each row and one for the end.", nameof(rowOffsets));
        }

        if (columnIndices.Length != values.Length)
        {
            throw new NumericsArgumentException("Supply one column for each value.", nameof(columnIndices));
        }

        if (rowOffsets[0] != 0 || rowOffsets[^1] != values.Length)
        {
            throw new NumericsArgumentException("The offsets must start at zero and end at the number of values.",
                nameof(rowOffsets));
        }

        // Check every offset first, so that each row below is a range of the entries.
        for (var i = 0; i < rowCount; i++)
        {
            if (rowOffsets[i + 1] < rowOffsets[i])
            {
                throw new NumericsArgumentException($"Row {i} ends before it starts.", nameof(rowOffsets));
            }
        }

        for (var i = 0; i < rowCount; i++)
        {
            for (var k = rowOffsets[i]; k < rowOffsets[i + 1]; k++)
            {
                CheckColumn(columnIndices[k], k, columnCount, nameof(columnIndices));
                if (k > rowOffsets[i] && columnIndices[k] <= columnIndices[k - 1])
                {
                    throw new NumericsArgumentException($"The columns of row {i} must increase.", nameof(columnIndices));
                }
            }
        }

        return new SparseMatrix<T>(columnCount, rowOffsets.ToArray(), columnIndices.ToArray(), values.ToArray());
    }

    /// <summary>Creates a matrix that stores the nonzero elements of a rank-two tensor.</summary>
    /// <remarks>NaN is stored. Negative zero is not.</remarks>
    /// <exception cref="NumericsArgumentException">The tensor does not have two dimensions, or it is too large. It can
    /// have up to <see cref="int.MaxValue"/> columns. Its rows, the elements of one row and the nonzero elements must
    /// each fit in an array.</exception>
    public static SparseMatrix<T> FromDense<T>(in ReadOnlyTensorSpan<T> matrix)
        where T : struct, IFloatingPointIeee754<T>
    {
        var (rows, columns) = Matrix.Dimensions(matrix);
        if (rows >= Array.MaxLength || (rows > 0 && columns > Array.MaxLength))
        {
            throw new NumericsArgumentException("The matrix has too many rows or columns.", nameof(matrix));
        }

        if (rows == 0 || columns == 0)
        {
            return new SparseMatrix<T>(columns, new int[rows + 1], [], []);
        }

        // A zero row stride repeats one row. Limit its entries so that all the copies will fit.
        var repeatRow = rows > 1 && matrix.Strides[0] == 0;
        var rowsToRead = repeatRow ? 1 : rows;
        var limit = repeatRow ? Array.MaxLength / rows : Array.MaxLength;
        var offsets = new int[rowsToRead + 1];

        // A zero column stride repeats one value across a row, so counting it needs neither a copy nor a scan.
        var repeatedValue = matrix.Strides[1] == 0;
        using var lanes = repeatedValue ? default : new MatrixLanes<T>(matrix, reread: false);
        var count = 0L;
        for (var i = 0; i < rowsToRead; i++)
        {
            if (repeatedValue)
            {
                count += matrix[i, 0] != T.Zero ? columns : 0;
            }
            else
            {
                foreach (var value in lanes.Get(i))
                {
                    count += value != T.Zero ? 1 : 0;
                }
            }

            if (count > limit)
            {
                throw new NumericsArgumentException("The matrix has too many nonzero elements.", nameof(matrix));
            }

            offsets[i + 1] = (int)count;
        }

        var stored = repeatRow ? count * rows : count;
        var columnIndices = new int[stored];
        var values = new T[stored];
        for (var i = 0; i < rowsToRead; i++)
        {
            var next = offsets[i];
            if (next == offsets[i + 1])
            {
                continue;
            }

            if (repeatedValue)
            {
                values.AsSpan(next, columns).Fill(matrix[i, 0]);
                for (var j = 0; j < columns; j++)
                {
                    columnIndices[next + j] = j;
                }

                continue;
            }

            var row = lanes.Get(i);
            for (var j = 0; j < row.Length; j++)
            {
                if (row[j] != T.Zero)
                {
                    columnIndices[next] = j;
                    values[next++] = row[j];
                }
            }
        }

        if (repeatRow)
        {
            offsets = RepeatRow(rows, offsets[1], columnIndices, values);
        }

        return new SparseMatrix<T>(columns, offsets, columnIndices, values);
    }

    // Copy the first compressed row directly within the final arrays.
    private static int[] RepeatRow<T>(int rows, int entries, int[] columnIndices, T[] values)
    {
        var offsets = new int[rows + 1];
        if (entries == 0)
        {
            return offsets;
        }

        offsets[1] = entries;
        for (var i = 1; i < rows; i++)
        {
            columnIndices.AsSpan(0, entries).CopyTo(columnIndices.AsSpan(offsets[i]));
            values.AsSpan(0, entries).CopyTo(values.AsSpan(offsets[i]));
            offsets[i + 1] = offsets[i] + entries;
        }

        return offsets;
    }

    private static void ValidateShape(int rowCount, int columnCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rowCount);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(rowCount, Array.MaxLength);
        ArgumentOutOfRangeException.ThrowIfNegative(columnCount);
    }

    private static void CheckColumn(int column, int entry, int columnCount, string name)
    {
        if ((uint)column >= (uint)columnCount)
        {
            throw new NumericsArgumentException(
                $"Entry {entry} is in column {column}, but the matrix has {columnCount} columns.", name);
        }
    }
}
