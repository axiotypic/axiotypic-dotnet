// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics.LinearAlgebra;

public static partial class Matrix
{
    /// <summary>
    /// Creates a matrix that shares <paramref name="values"/> with the caller and reads it in row-major order. A change
    /// to the array or to the matrix shows in both.
    /// </summary>
    /// <remarks>
    /// The array must have exactly one element for each cell. To use only the start of a longer array, call
    /// <see cref="NumericMatrix{T}(T[], int, int)"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rows"/> or <paramref name="columns"/> is negative.</exception>
    /// <exception cref="ArgumentException">
    /// The length of <paramref name="values"/> is not <paramref name="rows"/> times <paramref name="columns"/>.
    /// </exception>
    public static NumericMatrix<T> Wrap<T>(T[] values, int rows, int columns)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(values);
        CheckLength(values, rows, columns);
        return new NumericMatrix<T>(values, rows, columns);
    }

    /// <inheritdoc cref="Copy{T}(ReadOnlySpan{T}, int, int)"/>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is <see langword="null"/>.</exception>
    public static NumericMatrix<T> Copy<T>(T[] values, int rows, int columns)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(values);
        return Copy((ReadOnlySpan<T>)values, rows, columns);
    }

    /// <inheritdoc cref="Copy{T}(ReadOnlySpan{T}, int, int)"/>
    public static NumericMatrix<T> Copy<T>(Span<T> values, int rows, int columns)
        where T : struct, INumber<T>
    {
        return Copy((ReadOnlySpan<T>)values, rows, columns);
    }

    /// <summary>
    /// Creates a matrix with an independent copy of <paramref name="values"/>, read in row-major order.
    /// </summary>
    /// <remarks>
    /// There must be exactly one value for each cell. <see cref="Create{T}(ReadOnlySpan{T}, int, int)"/> accepts fewer
    /// and sets the remaining cells to zero.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rows"/> or <paramref name="columns"/> is negative.</exception>
    /// <exception cref="ArgumentException">
    /// The length of <paramref name="values"/> is not <paramref name="rows"/> times <paramref name="columns"/>.
    /// </exception>
    public static NumericMatrix<T> Copy<T>(ReadOnlySpan<T> values, int rows, int columns)
        where T : struct, INumber<T>
    {
        CheckLength(values, rows, columns);
        return Create(values, rows, columns);
    }

    /// <inheritdoc cref="Copy{T}(IReadOnlyList{IReadOnlyList{T}})"/>
    public static NumericMatrix<T> Copy<T>(T[][] rows)
        where T : struct, INumber<T>
    {
        return Copy((IReadOnlyList<IReadOnlyList<T>>)rows);
    }

    /// <summary>Creates a matrix with an independent copy of <paramref name="rows"/>, which must all have the same length.</summary>
    /// <remarks>
    /// No rows give a matrix with no columns. <see cref="Create{T}(IReadOnlyList{IReadOnlyList{T}})"/> accepts rows of
    /// unequal length. It pads or truncates each to the length of the first.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="rows"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A row is null or has a different length from the first row.</exception>
    /// <exception cref="OverflowException">The number of cells exceeds <see cref="int.MaxValue"/>.</exception>
    public static NumericMatrix<T> Copy<T>(IReadOnlyList<IReadOnlyList<T>> rows)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(rows);

        var count = rows.Count;
        if (count == 0)
        {
            return NumericMatrix<T>.Empty;
        }

        // Check all rows before sizing the result, so that a bad one cannot cause a large allocation.
        var columns = GetRow(0).Count;
        for (var i = 1; i < count; i++)
        {
            _ = GetFullRow(i);
        }

        var data = new T[checked(count * columns)];
        for (var i = 0; i < count; i++)
        {
            // The source can return a different row this time, so check the one that is copied.
            var row = GetFullRow(i);
            for (var j = 0; j < columns; j++)
            {
                data[i * columns + j] = row[j];
            }
        }

        return new NumericMatrix<T>(data, count, columns);

        IReadOnlyList<T> GetRow(int index) =>
            rows[index] ?? throw new ArgumentException($"The row at index {index} is null.", nameof(rows));

        IReadOnlyList<T> GetFullRow(int index)
        {
            var row = GetRow(index);
            return row.Count == columns
                ? row
                : throw new ArgumentException(
                    $"The row at index {index} has length {row.Count}, but the first row has length {columns}.",
                    nameof(rows));
        }
    }

    private static void CheckLength<T>(ReadOnlySpan<T> values, int rows, int columns)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rows);
        ArgumentOutOfRangeException.ThrowIfNegative(columns);

        // As an int, the number of cells could wrap around to the length of a short source.
        var cells = (long)rows * columns;
        if (values.Length != cells)
        {
            throw new ArgumentException(
                $"A {rows} by {columns} matrix needs {cells} values, but the source has {values.Length}.", nameof(values));
        }
    }
}
