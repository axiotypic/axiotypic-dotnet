// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using CommunityToolkit.HighPerformance;

namespace Axiotypic.Numerics.LinearAlgebra;

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

/// <summary>
/// <b>[Experimental]</b> A read-only matrix of numbers.
/// </summary>
/// <remarks>This is an <b>experimental</b> exploration of a matrix type implemented over
/// <see cref="ReadOnlyMemory2D{T}"/> and utilizing <see cref="TensorPrimitives"/>.
/// </remarks>
public readonly struct ReadOnlyNumericMatrix<T> : IEquatable<ReadOnlyNumericMatrix<T>>
    where T : struct, INumber<T>
{
    private readonly ReadOnlyMemory2D<T> _data;

    /// <summary>An empty matrix.</summary>
    public static readonly ReadOnlyNumericMatrix<T> Empty;

    /// <summary>Creates a read-only matrix of the given dimensions backed by a fresh zero-initialized <c>T[rows*columns]</c>.</summary>
    public ReadOnlyNumericMatrix(int rows, int columns)
        : this(CreateMemory(rows, columns))
    {
    }

    private static ReadOnlyMemory2D<T> CreateMemory(int rows, int columns)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rows);
        ArgumentOutOfRangeException.ThrowIfNegative(columns);
        return new ReadOnlyMemory2D<T>(new T[checked(rows * columns)], rows, columns);
    }

    /// <summary>Wraps a 2-D array as a read-only matrix; no copy is made.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <see langword="null"/>.</exception>
    public ReadOnlyNumericMatrix(T[,] data)
        : this(new Memory2D<T>(data ?? throw new ArgumentNullException(nameof(data))))
    {
    }

    /// <summary>
    /// Wraps the first <c>rows*columns</c> elements of a flat row-major <paramref name="data"/> array as a read-only
    /// matrix.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is negative.</exception>
    /// <exception cref="ArgumentException"><paramref name="data"/> has too few elements.</exception>
    public ReadOnlyNumericMatrix(T[] data, int rows, int columns)
        : this(new Memory2D<T>(data ?? throw new ArgumentNullException(nameof(data)), rows, columns))
    {
    }

    /// <summary>Wraps a <see cref="ReadOnlyMemory2D{T}"/> as a read-only matrix.</summary>
    public ReadOnlyNumericMatrix(ReadOnlyMemory2D<T> values)
    {
        _data = values;
    }

    internal const string PaddedStorage = "The rows of the matrix are not contiguous, so a tensor span cannot share them.";

    internal ReadOnlySpan2D<T> Span => _data.Span;

    /// <summary>
    /// Returns a read-only rank-two view sharing this matrix's storage when the rows are contiguous.
    /// Returns false for padded storage.
    /// </summary>
    public bool TryAsReadOnlyTensorSpan(out ReadOnlyTensorSpan<T> view)
    {
        if (!Span.TryGetSpan(out var values))
        {
            view = default;
            return false;
        }

        view = values.IsEmpty
            ? new ReadOnlyTensorSpan<T>(Array.Empty<T>(), [RowCount, ColumnCount])
            : new ReadOnlyTensorSpan<T>(values, [RowCount, ColumnCount]);
        return true;
    }

    /// <summary>
    /// Returns a read-only rank-two view sharing this matrix's storage. If the rows might be padded, call
    /// <see cref="TryAsReadOnlyTensorSpan"/> instead.
    /// </summary>
    /// <exception cref="InvalidOperationException">The rows are not contiguous.</exception>
    public ReadOnlyTensorSpan<T> AsReadOnlyTensorSpan() => TryAsReadOnlyTensorSpan(out var view)
        ? view
        : throw new InvalidOperationException(PaddedStorage);

    /// <summary>Gets the element at the given row and column.</summary>
    public T this[int row, int column]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _data.Span[row, column];
    }

    /// <summary>Gets the element at the given <paramref name="index"/>.</summary>
#pragma warning disable CA1043 // Use Integral Or String Argument For Indexers
    public T this[MatrixIndex index]
#pragma warning restore CA1043 // Use Integral Or String Argument For Indexers
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _data.Span[index.Row, index.Column];
    }

    /// <summary>Gets the number of rows.</summary>
    public int RowCount => _data.Height;

    /// <summary>Gets the number of columns.</summary>
    public int ColumnCount => _data.Width;

    /// <summary>
    /// Gets a <see cref="ReadOnlySpan{T}"/> representing the specified row of the matrix.
    /// </summary>
    public ReadOnlySpan<T> RowSpan(int row)
    {
        return _data.Span.GetRowSpan(row);
    }

    /// <summary>Adds <paramref name="other"/> to this matrix and returns a new matrix containing the result.</summary>
    public NumericMatrix<T> Add(NumericMatrix<T> other)
    {
        var destination = new NumericMatrix<T>(RowCount, ColumnCount);
        Matrix.Add(this, other, destination);
        return destination;
    }

    /// <summary>Returns <see langword="true"/> when the underlying <see cref="ReadOnlyMemory2D{T}"/> instances refer to the same data and shape.</summary>
    public bool Equals(ReadOnlyNumericMatrix<T> other)
    {
        return _data.Equals(other._data);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return obj is ReadOnlyNumericMatrix<T> matrix && Equals(matrix);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        return _data.GetHashCode();
    }

    /// <summary>
    /// Copies the elements of the matrix to a new 2D array.
    /// </summary>
    public T[,] ToArray()
    {
        return _data.ToArray();
    }

    /// <summary>Equality operator. See <see cref="Equals(ReadOnlyNumericMatrix{T})"/>.</summary>
    public static bool operator ==(ReadOnlyNumericMatrix<T> left, ReadOnlyNumericMatrix<T> right)
    {
        return left.Equals(right);
    }

    /// <summary>Inequality operator.</summary>
    public static bool operator !=(ReadOnlyNumericMatrix<T> left, ReadOnlyNumericMatrix<T> right)
    {
        return !(left == right);
    }
}
