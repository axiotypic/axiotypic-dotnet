// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics.LinearAlgebra;

/// <summary>Extension methods over <see cref="NumericMatrix{T}"/> and <see cref="ReadOnlyNumericMatrix{T}"/>.</summary>
public static partial class MatrixExtensions
{
    /// <summary>
    /// Returns a value indicating whether the matrix contains the specified value. The
    /// matrix is searched by rows.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Contains<T>(this NumericMatrix<T> matrix, T value)
        where T : struct, INumber<T>
    {
        return MatrixSearch.Contains(matrix.Span, value);
    }

    /// <summary>
    /// Returns a value indicating whether the matrix contains the specified value. The
    /// matrix is searched by rows.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Contains<T>(this ReadOnlyNumericMatrix<T> matrix, T value)
        where T : struct, INumber<T>
    {
        return MatrixSearch.Contains(matrix.Span, value);
    }

    /// <summary>
    /// Searches for an occurrence of any of the specified values anywhere in the matrix and
    /// returns <see langword="true"/> if found. If not found, returns <see langword="false"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool ContainsAny<T>(this NumericMatrix<T> matrix, ReadOnlySpan<T> values)
        where T : struct, INumber<T>
    {
        return MatrixSearch.ContainsAny(matrix.Span, values);
    }

    /// <summary>
    /// Searches for an occurrence of any of the specified values anywhere in the matrix and
    /// returns <see langword="true"/> if found. If not found, returns <see langword="false"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool ContainsAny<T>(this ReadOnlyNumericMatrix<T> matrix, ReadOnlySpan<T> values)
        where T : struct, INumber<T>
    {
        return MatrixSearch.ContainsAny(matrix.Span, values);
    }

    /// <summary>
    /// Searches for an occurrence of any of the specified values anywhere in the matrix and
    /// returns <see langword="true"/> if found. If not found, returns <see langword="false"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool ContainsAny<T>(this NumericMatrix<T> matrix, SearchValues<T> values)
        where T : struct, INumber<T>
    {
        return MatrixSearch.ContainsAny(matrix.Span, values);
    }

    /// <summary>
    /// Searches for an occurrence of any of the specified values anywhere in the matrix and
    /// returns <see langword="true"/> if found. If not found, returns <see langword="false"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool ContainsAny<T>(this ReadOnlyNumericMatrix<T> matrix, SearchValues<T> values)
        where T : struct, INumber<T>
    {
        return MatrixSearch.ContainsAny(matrix.Span, values);
    }

    /// <summary>
    /// Returns the location of the first occurrence of a specified value within the matrix
    /// searching by rows, or (-1, -1) if the value is not found.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static MatrixIndex IndexOf<T>(this NumericMatrix<T> matrix, T value)
        where T : struct, INumber<T>
    {
        return MatrixSearch.IndexOf(matrix.Span, value);
    }

    /// <summary>
    /// Returns the location of the first occurrence of a specified value within the matrix
    /// searching by rows, or (-1, -1) if the value is not found.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static MatrixIndex IndexOf<T>(this ReadOnlyNumericMatrix<T> matrix, T value)
        where T : struct, INumber<T>
    {
        return MatrixSearch.IndexOf(matrix.Span, value);
    }

    /// <summary>
    /// Returns the index of the first occurrence of a specified value in each row of the matrix. The column is -1 for
    /// a row without the value.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ReadOnlySpan<MatrixIndex> RowIndexesOf<T>(this NumericMatrix<T> matrix, T value)
        where T : struct, INumber<T>
    {
        return MatrixSearch.RowIndexesOf(matrix.Span, value);
    }

    /// <summary>
    /// Returns the index of the first occurrence of a specified value in each row of the matrix. The column is -1 for
    /// a row without the value.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ReadOnlySpan<MatrixIndex> RowIndexesOf<T>(this ReadOnlyNumericMatrix<T> matrix, T value)
        where T : struct, INumber<T>
    {
        return MatrixSearch.RowIndexesOf(matrix.Span, value);
    }

    /// <summary>
    /// Searches for the first index of any of the specified values in each row of the matrix. The column is -1 for
    /// a row with none of them.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ReadOnlySpan<MatrixIndex> RowIndexesOfAny<T>(this NumericMatrix<T> matrix, ReadOnlySpan<T> values)
        where T : struct, INumber<T>
    {
        return MatrixSearch.RowIndexesOfAny(matrix.Span, values);
    }

    /// <summary>
    /// Searches for the first index of any of the specified values in each row of the matrix. The column is -1 for
    /// a row with none of them.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ReadOnlySpan<MatrixIndex> RowIndexesOfAny<T>(this ReadOnlyNumericMatrix<T> matrix, ReadOnlySpan<T> values)
        where T : struct, INumber<T>
    {
        return MatrixSearch.RowIndexesOfAny(matrix.Span, values);
    }

    /// <summary>
    /// Searches for the first index of any of the specified values in each row of the matrix. The column is -1 for
    /// a row with none of them.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ReadOnlySpan<MatrixIndex> RowIndexesOfAny<T>(this NumericMatrix<T> matrix, SearchValues<T> values)
        where T : struct, INumber<T>
    {
        return MatrixSearch.RowIndexesOfAny(matrix.Span, values);
    }

    /// <summary>
    /// Searches for the first index of any of the specified values in each row of the matrix. The column is -1 for
    /// a row with none of them.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ReadOnlySpan<MatrixIndex> RowIndexesOfAny<T>(this ReadOnlyNumericMatrix<T> matrix, SearchValues<T> values)
        where T : struct, INumber<T>
    {
        return MatrixSearch.RowIndexesOfAny(matrix.Span, values);
    }
}
