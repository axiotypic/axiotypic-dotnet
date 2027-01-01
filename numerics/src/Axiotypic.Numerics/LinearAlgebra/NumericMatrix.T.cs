// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using CommunityToolkit.HighPerformance;

namespace Axiotypic.Numerics.LinearAlgebra;

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional
#pragma warning disable CA2225 // Operator overloads have named alternates

/// <summary><b>[Experimental]</b> A writable matrix view over <see cref="Memory2D{T}"/>.</summary>
/// <remarks>Copies of this struct share storage. Use <see cref="ToArray"/> for an independent copy.</remarks>
public readonly struct NumericMatrix<T> : IEquatable<NumericMatrix<T>>
    where T : struct, INumber<T>
{
    private readonly Memory2D<T> _data;

    /// <summary>An empty matrix.</summary>
    public static readonly NumericMatrix<T> Empty;

    /// <summary>Creates a matrix with new, zero-initialized storage.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is negative.</exception>
    /// <exception cref="OverflowException">The number of cells exceeds <see cref="int.MaxValue"/>.</exception>
    public NumericMatrix(int rows, int columns) : this(CreateMemory(rows, columns))
    {
    }

    internal static Memory2D<T> CreateMemory(int rows, int columns)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rows);
        ArgumentOutOfRangeException.ThrowIfNegative(columns);
        return new Memory2D<T>(new T[checked(rows * columns)], rows, columns);
    }

    /// <summary>Shares the storage of a two-dimensional array.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <see langword="null"/>.</exception>
    public NumericMatrix(T[,] data)
        : this(new Memory2D<T>(data ?? throw new ArgumentNullException(nameof(data))))
    {
    }

    /// <summary>
    /// Wraps the first <c>rows*columns</c> elements of a flat row-major <paramref name="data"/> array as a matrix.
    /// </summary>
    /// <remarks>
    /// The matrix ignores any later elements. To reject an array that is too long, call
    /// <see cref="Matrix.Wrap{T}(T[], int, int)"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is negative.</exception>
    /// <exception cref="ArgumentException"><paramref name="data"/> has too few elements.</exception>
    public NumericMatrix(T[] data, int rows, int columns)
        : this(Wrap(data, rows, columns))
    {
    }

    internal static Memory2D<T> Wrap(T[] data, int rows, int columns)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentOutOfRangeException.ThrowIfNegative(rows);
        ArgumentOutOfRangeException.ThrowIfNegative(columns);
        if ((long)rows * columns > data.Length)
        {
            throw new ArgumentException("The array has too few elements for the matrix.", nameof(data));
        }

        return new Memory2D<T>(data, rows, columns);
    }

    /// <summary>
    /// Builds a matrix by copying a jagged <paramref name="data"/> array into a 2-D array. Every row must have the same
    /// length. <see cref="Matrix.Create{T}(IReadOnlyList{IReadOnlyList{T}})"/> pads or truncates rows instead.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A row is null or has a different length from the first row.</exception>
    public NumericMatrix(T[][] data)
        : this(new Memory2D<T>(ToArray2D(data)))
    {
    }

    private static T[,] ToArray2D(T[][] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Length == 0)
        {
            return new T[0, 0];
        }

        // Check every row first, so that a bad one cannot cause a large allocation.
        var columns = data[0]?.Length;
        foreach (var row in data)
        {
            if (row is null || row.Length != columns)
            {
                throw new ArgumentException("Every row must be non-null and have the same length.", nameof(data));
            }
        }

        var result = new T[data.Length, data[0].Length];
        var rows = result.AsSpan2D();
        for (var i = 0; i < data.Length; i++)
        {
            data[i].CopyTo(rows.GetRowSpan(i));
        }

        return result;
    }

    /// <summary>Wraps a <see cref="Memory2D{T}"/> as a matrix.</summary>
    public NumericMatrix(Memory2D<T> values)
    {
        _data = values;
    }

    internal Span2D<T> Span => _data.Span;

    /// <summary>
    /// Returns a writable rank-two view sharing this matrix's storage when the rows are contiguous.
    /// Returns false for padded storage.
    /// </summary>
    public bool TryAsTensorSpan(out TensorSpan<T> view)
    {
        if (!Span.TryGetSpan(out var values))
        {
            view = default;
            return false;
        }

        view = values.IsEmpty
            ? new TensorSpan<T>(Array.Empty<T>(), [RowCount, ColumnCount])
            : new TensorSpan<T>(values, [RowCount, ColumnCount]);
        return true;
    }

    /// <summary>Returns a read-only rank-two view when the matrix has contiguous storage.</summary>
    public bool TryAsReadOnlyTensorSpan(out ReadOnlyTensorSpan<T> view)
    {
        return ((ReadOnlyNumericMatrix<T>)this).TryAsReadOnlyTensorSpan(out view);
    }

    /// <summary>
    /// Returns a writable rank-two view sharing this matrix's storage. If the rows might be padded, call
    /// <see cref="TryAsTensorSpan"/> instead.
    /// </summary>
    /// <exception cref="InvalidOperationException">The rows are not contiguous.</exception>
    public TensorSpan<T> AsTensorSpan() => TryAsTensorSpan(out var view)
        ? view
        : throw new InvalidOperationException(ReadOnlyNumericMatrix<T>.PaddedStorage);

    /// <inheritdoc cref="ReadOnlyNumericMatrix{T}.AsReadOnlyTensorSpan"/>
    public ReadOnlyTensorSpan<T> AsReadOnlyTensorSpan() => ((ReadOnlyNumericMatrix<T>)this).AsReadOnlyTensorSpan();

    /// <summary>
    /// Gets or sets the value at the specified row and column of the matrix.
    /// </summary>
    public T this[int row, int column]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _data.Span[row, column];
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set => _data.Span[row, column] = value;
    }

    /// <summary>Gets or sets the element at <paramref name="index"/>.</summary>
#pragma warning disable CA1043 // Use Integral Or String Argument For Indexers
    public T this[MatrixIndex index]
#pragma warning restore CA1043 // Use Integral Or String Argument For Indexers
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _data.Span[index.Row, index.Column];
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set => _data.Span[index.Row, index.Column] = value;
    }

    /// <summary>Gets the number of rows.</summary>
    public int RowCount => _data.Height;

    /// <summary>Gets the number of columns.</summary>
    public int ColumnCount => _data.Width;

    /// <summary>
    /// Gets a <see cref="Span{T}"/> representing the specified row of the matrix.
    /// </summary>
    public Span<T> RowSpan(int row)
    {
        return _data.Span.GetRowSpan(row);
    }

    /// <inheritdoc cref="ReadOnlyNumericMatrix{T}.Add"/>
    public NumericMatrix<T> Add(NumericMatrix<T> other) => AddElementwise(other);

    /// <inheritdoc cref="ReadOnlyNumericMatrix{T}.AddElementwise"/>
    public NumericMatrix<T> AddElementwise(ReadOnlyNumericMatrix<T> other) =>
        ((ReadOnlyNumericMatrix<T>)this).AddElementwise(other);

    /// <inheritdoc cref="ReadOnlyNumericMatrix{T}.MultiplyElementwise"/>
    public NumericMatrix<T> MultiplyElementwise(ReadOnlyNumericMatrix<T> other) =>
        ((ReadOnlyNumericMatrix<T>)this).MultiplyElementwise(other);

    /// <summary>Returns <see langword="true"/> when the underlying <see cref="Memory2D{T}"/> instances refer to the same data and shape.</summary>
    public bool Equals(NumericMatrix<T> other)
    {
        return _data.Equals(other._data);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return obj is NumericMatrix<T> matrix && Equals(matrix);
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

    /// <summary>Equality operator. See <see cref="Equals(NumericMatrix{T})"/>.</summary>
    public static bool operator ==(NumericMatrix<T> left, NumericMatrix<T> right)
    {
        return left.Equals(right);
    }

    /// <summary>Inequality operator. See <see cref="Equals(NumericMatrix{T})"/>.</summary>
    public static bool operator !=(NumericMatrix<T> left, NumericMatrix<T> right)
    {
        return !(left == right);
    }

    /// <summary>Implicitly returns a read-only view of <paramref name="matrix"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static implicit operator ReadOnlyNumericMatrix<T>(NumericMatrix<T> matrix)
    {
        return new(matrix._data);
    }
}
