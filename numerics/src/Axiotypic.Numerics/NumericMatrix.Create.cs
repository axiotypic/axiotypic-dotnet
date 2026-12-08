// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class Matrix
{
    /// <summary>
    /// Creates a new matrix from a sequence of values, copying them into the specified number of
    /// rows and columns.
    /// </summary>
    public static NumericMatrix<T> Create<T>(Span<T> source, int rows, int columns)
        where T : struct, INumber<T>
    {
        return Create((ReadOnlySpan<T>)source, rows, columns);
    }

    /// <summary>
    /// Creates a matrix by copying <paramref name="source"/> into the specified
    /// shape. <paramref name="source"/> must contain at most <c>rows*columns</c> elements.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rows"/> or <paramref name="columns"/> is negative.</exception>
    /// <exception cref="OverflowException"><c>rows * columns</c> overflows <see cref="int"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> is too long.</exception>
    public static NumericMatrix<T> Create<T>(ReadOnlySpan<T> source, int rows, int columns)
        where T : struct, INumber<T>
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rows);
        ArgumentOutOfRangeException.ThrowIfNegative(columns);

        var capacity = checked(rows * columns);

        if (source.Length == 0 && rows == 0 && columns == 0)
        {
            return NumericMatrix<T>.Empty;
        }

        if (source.Length > capacity)
        {
            ThrowHelper.ThrowArgumentException(nameof(source),
                "The source is too large to copy to the specified number of rows and columns.");
            return default; // unreachable
        }

        var result = new NumericMatrix<T>(rows, columns);

        for (var i = 0; i < rows; i++)
        {
            var offset = i * columns;

            if (offset >= source.Length)
            {
                break;
            }

            source.Slice(offset, Math.Min(columns, source.Length - offset)).CopyTo(result.RowSpan(i));
        }

        return result;
    }

    /// <summary>
    /// Creates a matrix from a row-of-rows. The first row determines the column
    /// count; subsequent rows that are shorter leave their trailing columns at
    /// <c>default(T)</c>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    public static NumericMatrix<T> Create<T>(IReadOnlyList<IReadOnlyList<T>> source)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(source);

        if (source.Count == 0)
        {
            return NumericMatrix<T>.Empty;
        }

        var firstRow = source[0] ?? throw new ArgumentException("Every row must be non-null.", nameof(source));
        var rows = source.Count;
        var columns = firstRow.Count;

        var result = new NumericMatrix<T>(rows, columns);

        for (var i = 0; i < rows; i++)
        {
            var row = source[i] ?? throw new ArgumentException("Every row must be non-null.", nameof(source));

            // 'missing' columns left initialized to default(T)

            for (var j = 0; j < Math.Min(columns, row.Count); j++)
            {
                result[i, j] = row[j];
            }
        }

        return result;
    }
}
