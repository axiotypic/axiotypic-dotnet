// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics.LinearAlgebra;

public static partial class Matrix
{
    /// <summary>Copies a rank-two tensor into a new matrix, preserving row and column order.</summary>
    /// <exception cref="NumericsArgumentException">The tensor does not have rank two.</exception>
    /// <exception cref="OverflowException">A dimension or the number of cells exceeds <see cref="int.MaxValue"/>.</exception>
    [OverloadResolutionPriority(-1)]
    public static NumericMatrix<T> Create<T>(ReadOnlyTensorSpan<T> source)
        where T : struct, INumber<T>
    {
        var (rows, columns) = TensorViews.Dimensions(source);
        if (rows == 0 && columns == 0)
        {
            return NumericMatrix<T>.Empty;
        }

        var data = new T[checked(rows * columns)];
        source.FlattenTo(data);
        return new NumericMatrix<T>(data, rows, columns);
    }

    /// <inheritdoc cref="Create{T}(ReadOnlyTensorSpan{T})"/>
    [OverloadResolutionPriority(-1)]
    public static NumericMatrix<T> Create<T>(TensorSpan<T> source)
        where T : struct, INumber<T>
    {
        return Create(source.AsReadOnlyTensorSpan());
    }

    /// <inheritdoc cref="Create{T}(ReadOnlySpan{T}, int, int)"/>
    public static NumericMatrix<T> Create<T>(Span<T> source, int rows, int columns)
        where T : struct, INumber<T>
    {
        return Create((ReadOnlySpan<T>)source, rows, columns);
    }

    /// <summary>
    /// Creates a matrix by copying <paramref name="source"/> into the specified
    /// shape in row-major order. Cells beyond the end of the source retain their default value.
    /// </summary>
    /// <remarks>To reject a source that is too short, call <see cref="Copy{T}(ReadOnlySpan{T}, int, int)"/>.</remarks>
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
        }

        var data = new T[capacity];
        source.CopyTo(data);
        return new NumericMatrix<T>(data, rows, columns);
    }

    /// <summary>
    /// Creates a matrix whose width is the length of the first row. Shorter rows are padded
    /// with <c>default(T)</c> and longer rows are truncated.
    /// </summary>
    /// <remarks>To reject rows of unequal length, call <see cref="Copy{T}(IReadOnlyList{IReadOnlyList{T}})"/>.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A row is null.</exception>
    /// <exception cref="OverflowException">The number of cells overflows <see cref="int"/>.</exception>
    public static NumericMatrix<T> Create<T>(IReadOnlyList<IReadOnlyList<T>> source)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(source);

        var rows = source.Count;
        if (rows == 0)
        {
            return NumericMatrix<T>.Empty;
        }

        // Padding to the first row's width can make the result much larger than the input.
        // Check all rows before sizing the result, as for the jagged matrix constructor.
        var columns = GetRow(0).Count;
        for (var i = 1; i < rows; i++)
        {
            _ = GetRow(i);
        }

        var data = new T[checked(rows * columns)];
        for (var i = 0; i < rows; i++)
        {
            var row = GetRow(i);

            var width = Math.Min(columns, row.Count);
            for (var j = 0; j < width; j++)
            {
                data[i * columns + j] = row[j];
            }
        }

        return new NumericMatrix<T>(data, rows, columns);

        IReadOnlyList<T> GetRow(int index) =>
            source[index] ?? throw new ArgumentException("Every row must be non-null.", nameof(source));
    }
}
